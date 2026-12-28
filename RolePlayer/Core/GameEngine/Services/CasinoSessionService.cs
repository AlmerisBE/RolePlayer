namespace RolePlayer.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;

public partial class CasinoSessionService : ICasinoSessionService {
    private readonly ILoggerService logger;
    private readonly IGameEngineFactory engineFactory;
    private readonly IEnumerable<IGameEventWatcher> eventWatchers;
    private readonly IChatBroadcaster chatBroadcaster;
    private readonly ICasinoLedgerService ledgerService;
    private readonly IHostDiceCoordinator hostDiceCoordinator;
    private readonly ISessionModeCoordinator modeCoordinator;
    private readonly CasinoEventRouter eventRouter;

    private readonly List<CasinoTableInstance> tables = new();
    private readonly Dictionary<string, Guid> playerSeatedTables = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<string> tellWarnings = new();
    private readonly Dictionary<Guid, Action<GameBroadcastRequest>> broadcastHandlers = new();
    private readonly Dictionary<Guid, Action<RoundPayoutEvent>> payoutHandlers = new();
    private readonly Dictionary<Guid, Action<int, int>> hostDiceHandlers = new();
    private readonly Dictionary<Guid, Action> stateNotifyHandlers = new();
    private readonly Dictionary<Guid, Action> gameFinishedHandlers = new();
    private readonly Dictionary<Guid, Action<string>> errorHandlers = new();

    private bool preferPrivateTells = true;
    private GameMessageLanguage messageLanguage = GameMessageLanguage.English;

    public bool IsOpen { get; private set; }
    public GameChatChannel PublicBroadcastChannel { get; set; } = GameChatChannel.Say;
    public HashSet<GameChatChannel> ListeningChannels { get; } = new() { GameChatChannel.Say, GameChatChannel.Tell };

    public bool PreferPrivateTells {
        get => this.preferPrivateTells;
        set {
            if (this.preferPrivateTells == value) return;
            this.preferPrivateTells = value;
            this.StateChanged?.Invoke();
        }
    }

    public bool FallbackToPublicOnTellFailure {
        get => this.chatBroadcaster.FallbackToPublicOnTellFailure;
        set {
            this.chatBroadcaster.FallbackToPublicOnTellFailure = value;
            this.StateChanged?.Invoke();
        }
    }

    public GameMessageLanguage MessageLanguage {
        get => this.messageLanguage;
        set {
            if (this.messageLanguage == value) return;
            this.messageLanguage = value;
            for (int i = 0; i < this.tables.Count; i++) {
                if (this.tables[i].Engine != null) {
                    this.tables[i].Engine!.MessageLanguage = value;
                }
            }
            this.StateChanged?.Invoke();
        }
    }

    public IReadOnlyList<CasinoTableInstance> Tables => this.tables;
    public IReadOnlyDictionary<string, Guid> PlayerSeatedTables => this.playerSeatedTables;
    public IReadOnlyList<string> TellWarnings => this.tellWarnings;

    public event Action? StateChanged;
    public event Action<string>? ErrorReported;

    [GeneratedRegex(@"[^a-z0-9]", RegexOptions.CultureInvariant)]
    private static partial Regex AliasSanitizerRegex();

    public CasinoSessionService(
        ILoggerService logger,
        IGameEngineFactory engineFactory,
        IEnumerable<IGameEventWatcher> eventWatchers,
        IChatBroadcaster chatBroadcaster,
        ICasinoLedgerService ledgerService,
        IHostDiceCoordinator hostDiceCoordinator,
        ISessionModeCoordinator modeCoordinator) {

        this.logger = logger;
        this.engineFactory = engineFactory;
        this.eventWatchers = eventWatchers;
        this.chatBroadcaster = chatBroadcaster;
        this.ledgerService = ledgerService;
        this.hostDiceCoordinator = hostDiceCoordinator;
        this.modeCoordinator = modeCoordinator;
        this.eventRouter = new CasinoEventRouter();
    }

    public bool OpenCasino(GameChatChannel publicChannel, IEnumerable<GameChatChannel> listeningChannels) {
        if (this.IsOpen) return true;

        if (!this.modeCoordinator.TryAcquireCasino()) {
            this.logger.Warning("[CasinoSessionService] Cannot open Casino mode while a Solo session is active.");
            this.ErrorReported?.Invoke("error_solo_active");
            return false;
        }

        this.PublicBroadcastChannel = publicChannel == GameChatChannel.Tell ? GameChatChannel.Say : publicChannel;
        this.ListeningChannels.Clear();
        if (listeningChannels != null) {
            foreach (var ch in listeningChannels) this.ListeningChannels.Add(ch);
        }
        if (this.ListeningChannels.Count == 0) {
            this.ListeningChannels.Add(this.PublicBroadcastChannel);
            this.ListeningChannels.Add(GameChatChannel.Tell);
        }

        this.ledgerService.Reset();
        this.hostDiceCoordinator.ClearAll();
        this.playerSeatedTables.Clear();
        this.tellWarnings.Clear();

        this.chatBroadcaster.TellDeliveryFailed += this.OnTellDeliveryFailed;

        foreach (var watcher in this.eventWatchers) {
            watcher.ClearParticipants();
            watcher.RestrictToParticipants = false;
            watcher.EventFired += this.OnGameEventFired;
            watcher.Start();
        }

        this.IsOpen = true;
        this.logger.Info("[CasinoSessionService] Casino session opened.");
        this.StateChanged?.Invoke();
        return true;
    }

    public void CloseCasino() {
        if (!this.IsOpen) return;

        this.chatBroadcaster.TellDeliveryFailed -= this.OnTellDeliveryFailed;
        this.chatBroadcaster.ClearQueue();

        foreach (var watcher in this.eventWatchers) {
            watcher.EventFired -= this.OnGameEventFired;
            watcher.ClearParticipants();
            watcher.Stop();
        }

        for (int i = this.tables.Count - 1; i >= 0; i--) {
            this.TeardownTableEngine(this.tables[i]);
        }

        this.tables.Clear();
        this.playerSeatedTables.Clear();
        this.hostDiceCoordinator.ClearAll();
        this.IsOpen = false;
        this.modeCoordinator.ReleaseCasino();

        this.logger.Info("[CasinoSessionService] Casino session closed.");
        this.StateChanged?.Invoke();
    }

    public CasinoTableInstance? AddTable(GameDefinition game, string? requestedAlias = null) {
        if (game == null) return null;

        string baseAlias = !string.IsNullOrWhiteSpace(requestedAlias)
            ? SanitizeAlias(requestedAlias)
            : DeriveDefaultAlias(game);

        string uniqueAlias = this.EnsureUniqueAlias(baseAlias, null);

        var table = new CasinoTableInstance {
            TableId = Guid.NewGuid(),
            Alias = uniqueAlias,
            Game = game,
            State = SessionState.Inactive,
            IsPaused = false
        };

        this.tables.Add(table);
        this.StateChanged?.Invoke();
        return table;
    }

    public bool RemoveTable(Guid tableId) {
        var table = this.FindTable(tableId);
        if (table == null) return false;

        this.TeardownTableEngine(table);
        this.UnseatAllPlayersAtTable(tableId);
        this.tables.Remove(table);
        this.StateChanged?.Invoke();
        return true;
    }

    public bool UpdateTableGame(Guid tableId, GameDefinition game) {
        if (game == null) return false;
        var table = this.FindTable(tableId);
        if (table == null || (table.State != SessionState.Inactive && table.State != SessionState.Finished)) return false;

        table.Game = game;
        table.Alias = this.EnsureUniqueAlias(DeriveDefaultAlias(game), table.TableId);
        this.StateChanged?.Invoke();
        return true;
    }

    public bool UpdateTableAlias(Guid tableId, string newAlias) {
        var table = this.FindTable(tableId);
        if (table == null) return false;

        string sanitized = SanitizeAlias(newAlias);
        if (string.IsNullOrEmpty(sanitized)) return false;

        table.Alias = this.EnsureUniqueAlias(sanitized, table.TableId);
        this.StateChanged?.Invoke();
        return true;
    }

    public bool StartTable(Guid tableId) {
        if (!this.IsOpen) return false;

        var table = this.FindTable(tableId);
        if (table == null || table.Game == null || table.Game.Stages.Count == 0) return false;
        if (table.Engine != null && table.Engine.IsRunning) return true;

        var engine = this.engineFactory.CreateEngine("StateMachineEngine");
        if (engine == null) {
            this.logger.Error($"[CasinoSessionService] Failed to create StateMachineEngine for table '{table.Alias}'.");
            return false;
        }

        this.TeardownTableEngine(table);
        table.Engine = engine;
        table.IsPaused = false;
        table.State = SessionState.InProgress;

        var config = new GameSessionConfig {
            Game = table.Game,
            BroadcastChannel = this.PublicBroadcastChannel,
            ListeningChannels = new HashSet<GameChatChannel>(this.ListeningChannels),
            MessageLanguage = this.messageLanguage
        };

        Action<GameBroadcastRequest> onBroadcast = req => this.OnTableBroadcastRequested(table, req);
        Action<RoundPayoutEvent> onPayouts = evt => this.OnTablePayoutsRecorded(table, evt);
        Action<int, int> onHostDice = (maxRoll, count) => this.hostDiceCoordinator.EnqueueHostRoll(table.TableId, maxRoll, count);
        Action onNotify = () => this.StateChanged?.Invoke();
        Action onFinished = () => this.OnTableGameFinished(table);
        Action<string> onError = key => this.ErrorReported?.Invoke(key);

        this.broadcastHandlers[table.TableId] = onBroadcast;
        this.payoutHandlers[table.TableId] = onPayouts;
        this.hostDiceHandlers[table.TableId] = onHostDice;
        this.stateNotifyHandlers[table.TableId] = onNotify;
        this.gameFinishedHandlers[table.TableId] = onFinished;
        this.errorHandlers[table.TableId] = onError;

        engine.TargetedBroadcastRequested += onBroadcast;
        engine.PayoutsRecorded += onPayouts;
        engine.HostDiceRollRequested += onHostDice;
        engine.ParticipantsChanged += onNotify;
        engine.BetsChanged += onNotify;
        engine.StageChanged += onNotify;
        engine.GameFinished += onFinished;
        engine.ErrorReported += onError;

        engine.Initialize(config);
        engine.Start();

        // Seat any players already assigned to this table into the freshly started engine
        foreach (var kvp in this.playerSeatedTables) {
            if (kvp.Value == table.TableId) engine.AddParticipant(kvp.Key);
        }

        this.logger.Info($"[CasinoSessionService] Started table '{table.Game.Name}' (!{table.Alias}).");
        this.StateChanged?.Invoke();
        return true;
    }

    public void PauseTable(Guid tableId) {
        var table = this.FindTable(tableId);
        if (table == null || table.Engine == null || !table.Engine.IsRunning) return;

        table.IsPaused = true;
        this.StateChanged?.Invoke();
    }

    public void ResumeTable(Guid tableId) {
        var table = this.FindTable(tableId);
        if (table == null || table.Engine == null || !table.Engine.IsRunning) return;

        table.IsPaused = false;
        this.StateChanged?.Invoke();
    }

    public void StopTable(Guid tableId) {
        var table = this.FindTable(tableId);
        if (table == null) return;

        this.TeardownTableEngine(table);
        table.State = SessionState.Inactive;
        table.IsPaused = false;
        this.StateChanged?.Invoke();
    }

    public void AdvanceTableStage(Guid tableId) {
        var table = this.FindTable(tableId);
        if (table?.Engine == null || !table.Engine.IsRunning) return;

        table.Engine.AdvanceStage();
        this.StateChanged?.Invoke();
    }

    public void SetTableVariable(Guid tableId, string key, object value) {
        var table = this.FindTable(tableId);
        if (table == null || string.IsNullOrWhiteSpace(key)) return;

        if (table.Engine != null && table.Engine.IsRunning) {
            table.Engine.SetVariable(key, value);
        }
        else {
            table.Game.InitialVariables[key] = value;
        }

        this.StateChanged?.Invoke();
    }

    public void AssignPlayerToTable(string playerName, Guid tableId) {
        if (string.IsNullOrWhiteSpace(playerName)) return;
        var table = this.FindTable(tableId);
        if (table == null) return;

        string cleanName = playerName.Trim();
        this.playerSeatedTables[cleanName] = tableId;
        table.Engine?.AddParticipant(cleanName);
        this.StateChanged?.Invoke();
    }

    public void UnseatPlayer(string playerName) {
        if (string.IsNullOrWhiteSpace(playerName)) return;

        if (this.playerSeatedTables.Remove(playerName.Trim())) {
            this.StateChanged?.Invoke();
        }
    }

    public string? GetPlayerActiveTableAlias(string playerName) {
        if (string.IsNullOrWhiteSpace(playerName)) return null;
        if (!this.playerSeatedTables.TryGetValue(playerName.Trim(), out Guid tableId)) return null;

        return this.FindTable(tableId)?.Alias;
    }

    public IReadOnlyList<string> GetSeatedPlayersForTable(Guid tableId) {
        var list = new List<string>();
        foreach (var kvp in this.playerSeatedTables) {
            if (kvp.Value == tableId) list.Add(kvp.Key);
        }
        return list;
    }

    public void SettlePlayer(string playerName, bool sendTellRecap = true) {
        var record = this.ledgerService.ConfirmSettlement(playerName);
        if (record == null) return;

        if (sendTellRecap) {
            string msg = this.ledgerService.FormatSettlementConfirmationMessage(record);
            this.SendPrivateOrPublic(record.PlayerName, msg);
        }

        this.StateChanged?.Invoke();
    }

    public void DismissTellWarnings() {
        this.tellWarnings.Clear();
        this.StateChanged?.Invoke();
    }

    public string BuildAdvertisementMessage(string? customIntro = null) {
        const int MaxLength = 480;
        var active = this.tables
            .Where(t => t.Engine != null && t.Engine.IsRunning && !t.IsPaused)
            .ToList();

        if (active.Count == 0) return string.Empty;

        string intro = !string.IsNullOrWhiteSpace(customIntro)
            ? customIntro.Trim()
            : GameMessageCatalog.Format(this.messageLanguage, "casino_ad_default_intro");

        string footer = GameMessageCatalog.Format(this.messageLanguage, "casino_ad_footer");

        // Try detailed format first (includes jackpot / buy-in / min bet highlights)
        var detailedEntries = active.Select(t => FormatAdvertisementTableEntry(t, includeHighlight: true)).ToList();
        string detailed = $"{intro} {string.Join(" | ", detailedEntries)} — {footer}";
        if (detailed.Length <= MaxLength) return detailed;

        // Fall back to compact format without highlights
        var compactEntries = active.Select(t => FormatAdvertisementTableEntry(t, includeHighlight: false)).ToList();
        string compact = $"{intro} {string.Join(" | ", compactEntries)} — {footer}";
        if (compact.Length <= MaxLength) return compact;

        // Hard safety truncation for FFXIV chat limit
        return compact.Substring(0, MaxLength - 3) + "...";
    }

    public bool BroadcastAdvertisement(string? customIntro = null, GameChatChannel channel = GameChatChannel.Shout) {
        if (!this.IsOpen) {
            this.ErrorReported?.Invoke("casino_ad_error_closed");
            return false;
        }

        string msg = this.BuildAdvertisementMessage(customIntro);
        if (string.IsNullOrWhiteSpace(msg)) {
            this.ErrorReported?.Invoke("casino_ad_error_no_active_tables");
            return false;
        }

        var targetChannel = channel == GameChatChannel.Tell ? GameChatChannel.Shout : channel;
        this.chatBroadcaster.Broadcast(msg, targetChannel);
        return true;
    }

    private static string FormatAdvertisementTableEntry(CasinoTableInstance table, bool includeHighlight) {
        string baseEntry = $"{table.Game.Name} (!join {table.Alias})";
        if (!includeHighlight || table.Engine == null) return baseEntry;

        var vars = table.Engine.Variables;
        if (vars.TryGetValue("derby_jackpot", out var jpObj) && TryReadPositiveLong(jpObj, out long jp)) {
            return $"{baseEntry} [Jackpot {FormatCompactGil(jp)}]";
        }
        if (vars.TryGetValue("entry_fee", out var feeObj) && TryReadPositiveLong(feeObj, out long fee)) {
            return $"{baseEntry} [Buy-in {FormatCompactGil(fee)}]";
        }
        if (vars.TryGetValue("min_bet", out var minObj) && TryReadPositiveLong(minObj, out long minBet)) {
            return $"{baseEntry} [Min {FormatCompactGil(minBet)}]";
        }
        return baseEntry;
    }

    private static bool TryReadPositiveLong(object? raw, out long value) {
        value = 0L;
        if (raw == null) return false;
        if (raw is long l) { value = l; return l > 0; }
        if (raw is int i) { value = i; return i > 0; }
        return long.TryParse(raw.ToString(), out value) && value > 0;
    }

    private static string FormatCompactGil(long amount) {
        if (amount >= 1_000_000L && amount % 1_000_000L == 0) return $"{amount / 1_000_000L}M";
        if (amount >= 1_000L && amount % 1_000L == 0) return $"{amount / 1_000L}k";
        return $"{amount}g";
    }

    private void OnGameEventFired(GameEvent gameEvent) {
        if (!this.IsOpen || gameEvent == null) return;

        if (gameEvent is ChatGameEvent chatEvent) {
            if (!this.ListeningChannels.Contains(chatEvent.Channel)) return;
        }

        // US-CAS-09: FIFO HostDiceCoordinator intercepts host dice rolls when a table requested RollHostDice
        if (gameEvent is DiceRollGameEvent diceEvent && diceEvent.IsLocalPlayer) {
            if (this.hostDiceCoordinator.TryConsumeHostRoll(diceEvent.MaxRoll, out Guid pendingTableId)) {
                var pendingTable = this.FindTable(pendingTableId);
                if (pendingTable?.Engine != null && pendingTable.Engine.IsRunning && !pendingTable.IsPaused) {
                    pendingTable.Engine.ProcessEvent(diceEvent);
                }
                return;
            }
        }

        var decision = this.eventRouter.Route(gameEvent, this.tables, this.playerSeatedTables);

        switch (decision.Kind) {
            case CasinoRouteOutcomeKind.GlobalCommand:
                this.HandleGlobalCommand(decision);
                break;

            case CasinoRouteOutcomeKind.RoutedToTable:
                if (decision.TargetTable?.Engine != null && decision.EffectiveEvent != null) {
                    decision.TargetTable.Engine.ProcessEvent(decision.EffectiveEvent);
                }
                break;

            case CasinoRouteOutcomeKind.Ambiguous:
                if (decision.EffectiveEvent != null && !string.IsNullOrWhiteSpace(decision.EffectiveEvent.Sender)) {
                    bool shouldHelp = decision.EffectiveEvent is ChatGameEvent ce && ce.Command.StartsWith('!') ||
                                      decision.EffectiveEvent is DiceRollGameEvent de && !de.IsLocalPlayer;
                    if (shouldHelp) {
                        string helpMsg = CasinoEventRouter.BuildAmbiguityHelpMessage(decision.EffectiveEvent, decision.AmbiguousCandidates, this.messageLanguage);
                        this.SendPrivateOrPublic(decision.EffectiveEvent.Sender, helpMsg);
                    }
                }
                break;
        }
    }

    private void HandleGlobalCommand(CasinoRouteDecision decision) {
        string sender = decision.EffectiveEvent?.Sender ?? string.Empty;
        if (string.IsNullOrWhiteSpace(sender)) return;

        switch (decision.GlobalCommand) {
            case "!tables":
                this.SendPrivateOrPublic(sender, CasinoEventRouter.BuildTablesListMessage(this.tables, this.messageLanguage));
                break;

            case "!help": {
                this.HandleGlobalHelp(sender, decision.GlobalArgument);
                break;
            }

            case "!join": {
                string aliasArg = SanitizeAlias(decision.GlobalArgument);
                var table = this.tables.FirstOrDefault(t =>
                    t.Engine != null && t.Engine.IsRunning && t.Alias.Equals(aliasArg, StringComparison.OrdinalIgnoreCase));

                if (table == null) {
                    var validAliases = this.tables
                        .Where(t => t.Engine != null && t.Engine.IsRunning)
                        .Select(t => $"!join {t.Alias} ({t.Game.Name})")
                        .ToList();

                    string msg = validAliases.Count > 0
                        ? GameMessageCatalog.Format(this.messageLanguage, "casino_table_not_found", string.Join(" | ", validAliases))
                        : GameMessageCatalog.Format(this.messageLanguage, "casino_no_tables_open");
                    this.SendPrivateOrPublic(sender, msg);
                    return;
                }

                this.AssignPlayerToTable(sender, table.TableId);
                string example = CasinoEventRouter.BuildExampleCommand(table, this.messageLanguage);
                this.SendPrivateOrPublic(sender, GameMessageCatalog.Format(this.messageLanguage, "casino_seated_at_table", table.Game.Name, table.Alias, example));
                break;
            }

            case "!leave": {
                string? previousAlias = this.GetPlayerActiveTableAlias(sender);
                this.UnseatPlayer(sender);
                var account = this.ledgerService.GetPlayerAccount(sender);
                string balanceHint = account != null && account.CurrentBalance != 0L
                    ? GameMessageCatalog.Format(this.messageLanguage, "casino_balance_hint")
                    : string.Empty;
                string msg = !string.IsNullOrEmpty(previousAlias)
                    ? GameMessageCatalog.Format(this.messageLanguage, "casino_left_table", previousAlias, balanceHint)
                    : GameMessageCatalog.Format(this.messageLanguage, "casino_not_seated", balanceHint);
                this.SendPrivateOrPublic(sender, msg);
                break;
            }

            case "!balance":
                this.SendPrivateOrPublic(sender, this.ledgerService.FormatPlayerBalanceMessage(sender));
                break;

            case "!cashout":
                this.SendPrivateOrPublic(sender, this.ledgerService.RequestCashout(sender));
                this.StateChanged?.Invoke();
                break;
        }
    }

    private void HandleGlobalHelp(string sender, string rawArgument) {
        string arg = SanitizeAlias(rawArgument);

        if (arg.Equals("casino", StringComparison.OrdinalIgnoreCase)) {
            this.SendPrivateOrPublic(sender, GameMessageCatalog.Format(this.messageLanguage, "casino_global_help"));
            return;
        }

        // Explicit !help <alias>
        if (!string.IsNullOrEmpty(arg)) {
            var targetTable = this.tables.FirstOrDefault(t =>
                t.Engine != null && t.Engine.IsRunning && t.Alias.Equals(arg, StringComparison.OrdinalIgnoreCase));

            if (targetTable == null) {
                var validAliases = this.tables
                    .Where(t => t.Engine != null && t.Engine.IsRunning)
                    .Select(t => $"!help {t.Alias} ({t.Game.Name})")
                    .ToList();

                string errMsg = validAliases.Count > 0
                    ? GameMessageCatalog.Format(this.messageLanguage, "casino_table_not_found", string.Join(" | ", validAliases))
                    : GameMessageCatalog.Format(this.messageLanguage, "casino_no_tables_open");
                this.SendPrivateOrPublic(sender, errMsg);
                return;
            }

            string tableHelp = targetTable.Engine!.BuildHelpMessage();
            string footer = GameMessageCatalog.Format(this.messageLanguage, "casino_help_table_footer", targetTable.Alias);
            this.SendPrivateOrPublic(sender, tableHelp + footer);
            return;
        }

        // No argument: if seated at an active table, send that table's help; otherwise send general Casino help
        if (this.playerSeatedTables.TryGetValue(sender, out Guid seatedId)) {
            var seatedTable = this.FindTable(seatedId);
            if (seatedTable?.Engine != null && seatedTable.Engine.IsRunning) {
                string tableHelp = seatedTable.Engine.BuildHelpMessage();
                string footer = GameMessageCatalog.Format(this.messageLanguage, "casino_help_table_footer", seatedTable.Alias);
                this.SendPrivateOrPublic(sender, tableHelp + footer);
                return;
            }
        }

        this.SendPrivateOrPublic(sender, GameMessageCatalog.Format(this.messageLanguage, "casino_global_help"));
    }

    private void OnTableBroadcastRequested(CasinoTableInstance table, GameBroadcastRequest request) {
        table.AppendMessageLog(request);

        bool sendPrivate = this.ShouldSendPrivate(request);
        if (sendPrivate && !string.IsNullOrWhiteSpace(request.TargetPlayer)) {
            this.chatBroadcaster.SendTell(request.TargetPlayer, request.Message, this.PublicBroadcastChannel);
        }
        else {
            this.chatBroadcaster.Broadcast(request.Message, this.PublicBroadcastChannel);
        }

        this.StateChanged?.Invoke();
    }

    private bool ShouldSendPrivate(GameBroadcastRequest request) {
        if (!this.preferPrivateTells) return false;
        if (string.IsNullOrWhiteSpace(request.TargetPlayer)) return false;

        return request.Audience switch {
            MessageAudience.PrivateToSender => true,
            MessageAudience.ReplyToSource => request.SourceChannel == GameChatChannel.Tell,
            _ => false
        };
    }

    private void SendPrivateOrPublic(string targetPlayer, string message) {
        if (this.preferPrivateTells && !string.IsNullOrWhiteSpace(targetPlayer)) {
            this.chatBroadcaster.SendTell(targetPlayer, message, this.PublicBroadcastChannel);
        }
        else {
            this.chatBroadcaster.Broadcast(message, this.PublicBroadcastChannel);
        }
    }

    private void OnTablePayoutsRecorded(CasinoTableInstance table, RoundPayoutEvent payoutEvent) {
        table.AppendRoundHistory(payoutEvent);
        this.ledgerService.RecordRoundPayouts(table.DisplayLabel, payoutEvent);
        this.StateChanged?.Invoke();
    }

    private void OnTableGameFinished(CasinoTableInstance table) {
        table.State = SessionState.Finished;
        table.IsPaused = false;
        this.hostDiceCoordinator.ClearTable(table.TableId);
        this.StateChanged?.Invoke();
    }

    private void OnTellDeliveryFailed(string targetPlayer, string reason) {
        if (this.tellWarnings.Count >= 10) this.tellWarnings.RemoveAt(0);
        this.tellWarnings.Add($"/tell -> {targetPlayer} : {reason}");
        this.StateChanged?.Invoke();
    }

    private void TeardownTableEngine(CasinoTableInstance table) {
        this.hostDiceCoordinator.ClearTable(table.TableId);

        if (table.Engine != null) {
            if (this.broadcastHandlers.Remove(table.TableId, out var onBroadcast))
                table.Engine.TargetedBroadcastRequested -= onBroadcast;
            if (this.payoutHandlers.Remove(table.TableId, out var onPayouts))
                table.Engine.PayoutsRecorded -= onPayouts;
            if (this.hostDiceHandlers.Remove(table.TableId, out var onHostDice))
                table.Engine.HostDiceRollRequested -= onHostDice;
            if (this.stateNotifyHandlers.Remove(table.TableId, out var onNotify)) {
                table.Engine.ParticipantsChanged -= onNotify;
                table.Engine.BetsChanged -= onNotify;
                table.Engine.StageChanged -= onNotify;
            }
            if (this.gameFinishedHandlers.Remove(table.TableId, out var onFinished))
                table.Engine.GameFinished -= onFinished;
            if (this.errorHandlers.Remove(table.TableId, out var onError))
                table.Engine.ErrorReported -= onError;

            table.Engine.Stop();
            table.Engine.Dispose();
            table.Engine = null;
        }
    }

    private void UnseatAllPlayersAtTable(Guid tableId) {
        var toRemove = this.playerSeatedTables
            .Where(kvp => kvp.Value == tableId)
            .Select(kvp => kvp.Key)
            .ToList();

        foreach (var player in toRemove) this.playerSeatedTables.Remove(player);
    }

    private CasinoTableInstance? FindTable(Guid tableId) {
        for (int i = 0; i < this.tables.Count; i++) {
            if (this.tables[i].TableId == tableId) return this.tables[i];
        }
        return null;
    }

    private string EnsureUniqueAlias(string baseAlias, Guid? excludeTableId) {
        string clean = string.IsNullOrEmpty(baseAlias) ? "table" : baseAlias;
        if (!this.IsAliasTaken(clean, excludeTableId)) return clean;

        int suffix = 1;
        while (true) {
            string candidate = $"{clean}{suffix}";
            if (!this.IsAliasTaken(candidate, excludeTableId)) return candidate;
            suffix++;
        }
    }

    private bool IsAliasTaken(string alias, Guid? excludeTableId) {
        for (int i = 0; i < this.tables.Count; i++) {
            if (excludeTableId.HasValue && this.tables[i].TableId == excludeTableId.Value) continue;
            if (this.tables[i].Alias.Equals(alias, StringComparison.OrdinalIgnoreCase)) return true;
        }
        return false;
    }

    private static string DeriveDefaultAlias(GameDefinition game) {
        if (!string.IsNullOrWhiteSpace(game.DefaultAlias)) {
            string sanitized = SanitizeAlias(game.DefaultAlias);
            if (!string.IsNullOrEmpty(sanitized)) return sanitized;
        }

        string name = game.Name ?? string.Empty;
        if (name.Contains("Blackjack", StringComparison.OrdinalIgnoreCase)) return "bj";
        if (name.Contains("Poker", StringComparison.OrdinalIgnoreCase)) return "poker";
        if (name.Contains("Roulette", StringComparison.OrdinalIgnoreCase)) return "roulette";
        if (name.Contains("Slot", StringComparison.OrdinalIgnoreCase)) return "slots";
        if (name.Contains("Derby", StringComparison.OrdinalIgnoreCase)) return "derby";
        if (name.Contains("Dart", StringComparison.OrdinalIgnoreCase)) return "darts";

        string cleanName = SanitizeAlias(name);
        if (cleanName.Length > 10) cleanName = cleanName.Substring(0, 10);
        return string.IsNullOrEmpty(cleanName) ? "table" : cleanName;
    }

    private static string SanitizeAlias(string raw) {
        if (string.IsNullOrWhiteSpace(raw)) return string.Empty;
        return AliasSanitizerRegex().Replace(raw.Trim().ToLowerInvariant(), string.Empty);
    }

    public void Dispose() {
        this.CloseCasino();
    }
}
