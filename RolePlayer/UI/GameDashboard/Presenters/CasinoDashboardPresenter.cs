namespace RolePlayer.UI.GameDashboard.Presenters;

using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.API.GameEvents.Contracts;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.UI.GameDashboard.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;

public class CasinoDashboardPresenter : ICasinoDashboardPresenter {
    private readonly IGameLibraryService libraryService;
    private readonly ICasinoSessionService casinoSession;
    private readonly ICasinoLedgerService ledgerService;
    private readonly ISessionModeCoordinator modeCoordinator;
    private readonly ITargetManager targetManager;
    private readonly IEmoteCache emoteCache;
    private readonly IObjectTable objectTable;
    private readonly IDataManager dataManager;
    private readonly IPlayerNameNormalizer nameNormalizer;
    private readonly IConfigurationService? configurationService;
    private readonly Func<IPlayerCharacter, uint> worldIdReader;
    private readonly Func<uint, string> worldNameResolver;
    private readonly Dictionary<uint, string> worldNameCache = new();

    private string advertisementIntro = string.Empty;
    private GameChatChannel advertisementChannel = GameChatChannel.Shout;

    public bool IsCasinoOpen => this.casinoSession.IsOpen;
    public bool IsSoloActive => this.modeCoordinator.IsSoloActive;
    public bool ShowCloseConfirmation { get; private set; }

    public GameChatChannel PublicBroadcastChannel { get; private set; } = GameChatChannel.Say;
    public HashSet<GameChatChannel> ListeningChannels { get; } = new() { GameChatChannel.Say, GameChatChannel.Tell };

    public bool PreferPrivateTells {
        get => this.casinoSession.PreferPrivateTells;
        set => this.casinoSession.PreferPrivateTells = value;
    }

    public bool FallbackToPublicOnTellFailure {
        get => this.casinoSession.FallbackToPublicOnTellFailure;
        set => this.casinoSession.FallbackToPublicOnTellFailure = value;
    }

    public bool SendTellOnSettlement { get; set; } = true;

    public GameMessageLanguage MessageLanguage {
        get => this.casinoSession.MessageLanguage;
        set {
            this.casinoSession.MessageLanguage = value;
            if (this.configurationService != null) {
                this.configurationService.GetConfig().GameMessageLanguage = value.ToCode();
                this.configurationService.Save();
            }
        }
    }

    public string AdvertisementIntro {
        get => this.advertisementIntro;
        set {
            string clean = value ?? string.Empty;
            if (this.advertisementIntro == clean) return;
            this.advertisementIntro = clean;
            if (this.configurationService != null) {
                this.configurationService.GetConfig().CasinoAdvertisementIntro = clean;
                this.configurationService.Save();
            }
        }
    }

    public GameChatChannel AdvertisementChannel {
        get => this.advertisementChannel;
        set => this.advertisementChannel = value == GameChatChannel.Tell ? GameChatChannel.Shout : value;
    }

    public string AdvertisementPreview => this.casinoSession.BuildAdvertisementMessage(this.advertisementIntro);

    public bool HasActiveTables =>
        this.casinoSession.Tables.Any(t => t.Engine != null && t.Engine.IsRunning && !t.IsPaused);

    public IReadOnlyList<GameDefinition> AvailableGames =>
        this.libraryService.GetAvailableGames() as IReadOnlyList<GameDefinition> ?? this.libraryService.GetAvailableGames().ToList();

    public IReadOnlyList<EnrichedEmote> EmotesCache => this.emoteCache.GetCachedEmotes();
    public IReadOnlyList<CasinoTableInstance> Tables => this.casinoSession.Tables;

    public Guid? SelectedTableId { get; private set; }
    public CasinoTableInstance? SelectedTable =>
        this.SelectedTableId.HasValue
            ? this.casinoSession.Tables.FirstOrDefault(t => t.TableId == this.SelectedTableId.Value)
            : null;

    public CasinoBankSummary BankSummary => this.ledgerService.GetBankSummary();

    public string? SelectedPlayerName { get; private set; }
    public CasinoPlayerAccount? SelectedPlayerAccount =>
        string.IsNullOrWhiteSpace(this.SelectedPlayerName)
            ? null
            : this.ledgerService.GetPlayerAccount(this.SelectedPlayerName);

    public string PlayerSearchFilter { get; set; } = string.Empty;
    public CasinoPlayerStatus? PlayerStatusFilter { get; set; }
    public CasinoPlayerSortColumn SortColumn { get; set; } = CasinoPlayerSortColumn.StatusThenBalance;
    public bool SortDescending { get; set; } = true;

    public IReadOnlyList<CasinoPlayerAccount> FilteredAccounts {
        get {
            IEnumerable<CasinoPlayerAccount> query = this.ledgerService.GetAllAccounts();

            if (!string.IsNullOrWhiteSpace(this.PlayerSearchFilter)) {
                string term = this.PlayerSearchFilter.Trim();
                query = query.Where(a => a.PlayerName.Contains(term, StringComparison.OrdinalIgnoreCase));
            }

            if (this.PlayerStatusFilter.HasValue) {
                var filter = this.PlayerStatusFilter.Value;
                query = query.Where(a => a.Status == filter);
            }

            query = this.SortColumn switch {
                CasinoPlayerSortColumn.Name => this.SortDescending
                    ? query.OrderByDescending(a => a.PlayerName, StringComparer.OrdinalIgnoreCase)
                    : query.OrderBy(a => a.PlayerName, StringComparer.OrdinalIgnoreCase),
                CasinoPlayerSortColumn.Balance => this.SortDescending
                    ? query.OrderByDescending(a => a.CurrentBalance).ThenBy(a => a.PlayerName, StringComparer.OrdinalIgnoreCase)
                    : query.OrderBy(a => a.CurrentBalance).ThenBy(a => a.PlayerName, StringComparer.OrdinalIgnoreCase),
                CasinoPlayerSortColumn.Status => this.SortDescending
                    ? query.OrderByDescending(a => StatusPriority(a.Status)).ThenBy(a => a.PlayerName, StringComparer.OrdinalIgnoreCase)
                    : query.OrderBy(a => StatusPriority(a.Status)).ThenBy(a => a.PlayerName, StringComparer.OrdinalIgnoreCase),
                _ => query
                    .OrderByDescending(a => StatusPriority(a.Status))
                    .ThenByDescending(a => Math.Abs(a.CurrentBalance))
                    .ThenBy(a => a.PlayerName, StringComparer.OrdinalIgnoreCase)
            };

            return query.ToList();
        }
    }

    public string CurrentTargetName => this.ResolveTargetParticipantName();
    public string LastErrorKey { get; private set; } = string.Empty;
    public IReadOnlyList<string> TellWarnings => this.casinoSession.TellWarnings;

    [ActivatorUtilitiesConstructor]
    public CasinoDashboardPresenter(
        IGameLibraryService libraryService,
        ICasinoSessionService casinoSession,
        ICasinoLedgerService ledgerService,
        ISessionModeCoordinator modeCoordinator,
        ITargetManager targetManager,
        IEmoteCache emoteCache,
        IObjectTable objectTable,
        IDataManager dataManager,
        IPlayerNameNormalizer nameNormalizer,
        IConfigurationService configurationService)
        : this(libraryService, casinoSession, ledgerService, modeCoordinator, targetManager, emoteCache, objectTable, dataManager, nameNormalizer, null, null, configurationService) { }

    public CasinoDashboardPresenter(
        IGameLibraryService libraryService,
        ICasinoSessionService casinoSession,
        ICasinoLedgerService ledgerService,
        ISessionModeCoordinator modeCoordinator,
        ITargetManager targetManager,
        IEmoteCache emoteCache,
        IObjectTable objectTable,
        IDataManager dataManager,
        IPlayerNameNormalizer nameNormalizer,
        Func<IPlayerCharacter, uint>? worldIdReader = null,
        Func<uint, string>? worldNameResolver = null,
        IConfigurationService? configurationService = null) {

        this.libraryService = libraryService;
        this.casinoSession = casinoSession;
        this.ledgerService = ledgerService;
        this.modeCoordinator = modeCoordinator;
        this.targetManager = targetManager;
        this.emoteCache = emoteCache;
        this.objectTable = objectTable;
        this.dataManager = dataManager;
        this.nameNormalizer = nameNormalizer;
        this.configurationService = configurationService;
        this.worldIdReader = worldIdReader ?? (p => p.HomeWorld.RowId);
        this.worldNameResolver = worldNameResolver ?? this.ResolveLuminaWorldName;

        if (this.configurationService != null) {
            this.casinoSession.MessageLanguage = GameMessageLanguageExtensions.Parse(this.configurationService.GetConfig().GameMessageLanguage);
            this.advertisementIntro = this.configurationService.GetConfig().CasinoAdvertisementIntro ?? string.Empty;
        }

        this.casinoSession.ErrorReported += this.OnErrorReported;
    }

    public bool OpenCasino() {
        this.DismissError();
        this.ShowCloseConfirmation = false;
        return this.casinoSession.OpenCasino(this.PublicBroadcastChannel, this.ListeningChannels);
    }

    public void RequestCloseCasino() {
        if (!this.IsCasinoOpen) return;

        if (this.BankSummary.HasUnsettledBalances) {
            this.ShowCloseConfirmation = true;
            return;
        }

        this.ConfirmCloseCasino();
    }

    public void ConfirmCloseCasino() {
        this.ShowCloseConfirmation = false;
        this.SelectedTableId = null;
        this.SelectedPlayerName = null;
        this.casinoSession.CloseCasino();
    }

    public void CancelCloseCasino() {
        this.ShowCloseConfirmation = false;
    }

    public void SetPublicBroadcastChannel(GameChatChannel channel) {
        if (channel == GameChatChannel.Tell) return;
        this.PublicBroadcastChannel = channel;
        this.ListeningChannels.Add(channel);
        this.casinoSession.PublicBroadcastChannel = channel;
        this.casinoSession.ListeningChannels.Add(channel);
    }

    public void ToggleListeningChannel(GameChatChannel channel) {
        if (!this.ListeningChannels.Add(channel)) {
            if (this.ListeningChannels.Count > 1) this.ListeningChannels.Remove(channel);
        }

        this.casinoSession.ListeningChannels.Clear();
        foreach (var ch in this.ListeningChannels) this.casinoSession.ListeningChannels.Add(ch);
    }

    public CasinoTableInstance? AddTable(GameDefinition? game = null) {
        var targetGame = game ?? this.PickDefaultCasinoGame();
        if (targetGame == null) return null;

        if (!this.IsCasinoOpen && !this.OpenCasino()) return null;

        var table = this.casinoSession.AddTable(targetGame);
        if (table != null) this.SelectedTableId = table.TableId;
        return table;
    }

    public void RemoveTable(Guid tableId) {
        if (this.casinoSession.RemoveTable(tableId) && this.SelectedTableId == tableId) {
            this.SelectedTableId = this.casinoSession.Tables.FirstOrDefault()?.TableId;
        }
    }

    public void SelectTable(Guid? tableId) {
        this.SelectedTableId = tableId;
    }

    public void UpdateTableGame(Guid tableId, GameDefinition game) {
        this.casinoSession.UpdateTableGame(tableId, game);
    }

    public void UpdateTableAlias(Guid tableId, string alias) {
        this.casinoSession.UpdateTableAlias(tableId, alias);
    }

    public void StartTable(Guid tableId) {
        this.DismissError();
        if (!this.IsCasinoOpen && !this.OpenCasino()) return;
        this.casinoSession.StartTable(tableId);
    }

    public void PauseOrResumeTable(Guid tableId) {
        var table = this.casinoSession.Tables.FirstOrDefault(t => t.TableId == tableId);
        if (table == null) return;

        if (table.IsPaused) this.casinoSession.ResumeTable(tableId);
        else this.casinoSession.PauseTable(tableId);
    }

    public void StopTable(Guid tableId) {
        this.casinoSession.StopTable(tableId);
    }

    public void AdvanceTableStage(Guid tableId) {
        this.DismissError();
        this.casinoSession.AdvanceTableStage(tableId);
    }

    public void SetTableVariable(Guid tableId, string key, object value) {
        this.casinoSession.SetTableVariable(tableId, key, value);
    }

    public void AssignTargetToSelectedTable() {
        if (!this.SelectedTableId.HasValue) return;
        string target = this.CurrentTargetName;
        if (string.IsNullOrWhiteSpace(target)) return;

        this.casinoSession.AssignPlayerToTable(target, this.SelectedTableId.Value);
    }

    public void UnseatPlayer(string playerName) {
        this.casinoSession.UnseatPlayer(playerName);
    }

    public string? GetPlayerActiveTableAlias(string playerName) {
        return this.casinoSession.GetPlayerActiveTableAlias(playerName);
    }

    public IReadOnlyList<string> GetSeatedPlayers(Guid tableId) {
        return this.casinoSession.GetSeatedPlayersForTable(tableId);
    }

    public void SelectPlayer(string? playerName) {
        this.SelectedPlayerName = playerName;
    }

    public void SettlePlayer(string playerName) {
        this.casinoSession.SettlePlayer(playerName, this.SendTellOnSettlement);
    }

    public void DismissError() {
        this.LastErrorKey = string.Empty;
    }

    public void DismissTellWarnings() {
        this.casinoSession.DismissTellWarnings();
    }

    public bool BroadcastAdvertisement() {
        this.DismissError();
        return this.casinoSession.BroadcastAdvertisement(this.advertisementIntro, this.advertisementChannel);
    }

    private void OnErrorReported(string key) {
        this.LastErrorKey = key;
    }

    private GameDefinition? PickDefaultCasinoGame() {
        var games = this.AvailableGames;
        if (games.Count == 0) return null;

        var preferred = games.FirstOrDefault(g => !string.IsNullOrWhiteSpace(g.DefaultAlias));
        return preferred ?? games[0];
    }

    private static int StatusPriority(CasinoPlayerStatus status) {
        return status switch {
            CasinoPlayerStatus.PendingCashout => 3,
            CasinoPlayerStatus.InGame => 2,
            _ => 1
        };
    }

    private string ResolveTargetParticipantName() {
        var target = this.targetManager.Target;
        if (target == null || target.Name == null) return string.Empty;

        string normalized = this.nameNormalizer.Normalize(target.Name.TextValue);
        if (string.IsNullOrEmpty(normalized)) return string.Empty;

        if (target is IPlayerCharacter targetPlayer && !normalized.Contains('@')) {
            uint targetWorldId = this.worldIdReader(targetPlayer);
            uint localWorldId = this.objectTable.LocalPlayer != null ? this.worldIdReader(this.objectTable.LocalPlayer) : 0u;

            if (targetWorldId != 0 && localWorldId != 0 && targetWorldId != localWorldId) {
                string worldName = this.worldNameResolver(targetWorldId);
                if (!string.IsNullOrEmpty(worldName)) return $"{normalized}@{worldName}";
            }
        }

        return normalized;
    }

    private string ResolveLuminaWorldName(uint worldId) {
        if (this.worldNameCache.TryGetValue(worldId, out var cached)) return cached;

        var sheet = this.dataManager.GetExcelSheet<World>();
        if (sheet == null) return string.Empty;

        var row = sheet.GetRowOrDefault(worldId);
        if (!row.HasValue) return string.Empty;

        string worldName = row.Value.Name.ToString();
        if (!string.IsNullOrEmpty(worldName)) this.worldNameCache[worldId] = worldName;
        return worldName;
    }

    public void Dispose() {
        this.casinoSession.ErrorReported -= this.OnErrorReported;
    }
}
