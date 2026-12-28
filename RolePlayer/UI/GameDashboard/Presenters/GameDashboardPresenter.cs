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

public class GameDashboardPresenter : IGameDashboardPresenter {
    private IGameLibraryService libraryService;
    private IGameSessionService sessionService;
    private ITargetManager targetManager;
    private IEmoteCache emoteCache;
    private IObjectTable objectTable;
    private IDataManager dataManager;
    private IPlayerNameNormalizer nameNormalizer;
    private ISessionModeCoordinator? modeCoordinator;
    private IConfigurationService? configurationService;
    private Func<IPlayerCharacter, uint> worldIdReader;
    private Func<uint, string> worldNameResolver;

    private Dictionary<uint, string> worldNameCache = new();

    public IReadOnlyList<GameDefinition> AvailableGames =>
        this.libraryService.GetAvailableGames() as IReadOnlyList<GameDefinition> ?? this.libraryService.GetAvailableGames().ToList();
    public IReadOnlyList<EnrichedEmote> EmotesCache => this.emoteCache.GetCachedEmotes();
    public GameDefinition? SelectedGame { get; private set; }
    public GameChatChannel SelectedBroadcastChannel { get; private set; } = GameChatChannel.Say;
    public HashSet<GameChatChannel> SelectedChannels { get; private set; } = new() { GameChatChannel.Say };
    public GameMessageLanguage SelectedMessageLanguage { get; private set; } = GameMessageLanguage.English;
    public SessionState CurrentState => this.sessionService.CurrentState;
    public IReadOnlyList<string> Participants => this.sessionService.Participants;

    public IReadOnlyDictionary<string, object> ActiveVariables {
        get {
            if (this.CurrentState != SessionState.Inactive) return this.sessionService.SessionVariables;
            return this.SelectedGame?.InitialVariables ?? new Dictionary<string, object>();
        }
    }

    public IReadOnlyList<TimeSpan> RemainingTimers => this.sessionService.RemainingTimers;
    public string CurrentStageName => this.sessionService.CurrentStageName;
    public string NextManualStageName => this.sessionService.NextManualStageName;
    public string CurrentStageDescription => this.sessionService.CurrentStageDescription;
    public string CurrentTargetName => this.ResolveTargetParticipantName();
    public string LastErrorKey { get; private set; } = string.Empty;
    public bool IsCasinoActive => this.modeCoordinator?.IsCasinoActive ?? false;

    public bool AllowChatRegistration {
        get {
            if (this.CurrentState != SessionState.Inactive) return this.sessionService.AllowChatRegistration;
            return this.SelectedGame?.AllowChatRegistration ?? false;
        }
        set {
            if (this.CurrentState != SessionState.Inactive) {
                this.sessionService.AllowChatRegistration = value;
            }
            else if (this.SelectedGame != null) {
                this.SelectedGame.AllowChatRegistration = value;
                this.SaveGameConfig();
            }
        }
    }

    public IReadOnlyList<PlayerBet> ActiveBets => this.sessionService.ActiveBets;
    public IReadOnlyList<PayoutRecord> LastRoundPayouts => this.sessionService.LastRoundPayouts;
    public long TotalBetPool {
        get {
            long sum = 0L;
            var bets = this.sessionService.ActiveBets;
            for (int i = 0; i < bets.Count; i++) sum += bets[i].Amount;
            return sum;
        }
    }

    [ActivatorUtilitiesConstructor]
    public GameDashboardPresenter(
        IGameLibraryService libraryService,
        IGameSessionService sessionService,
        ITargetManager targetManager,
        IEmoteCache emoteCache,
        IObjectTable objectTable,
        IDataManager dataManager,
        IPlayerNameNormalizer nameNormalizer,
        ISessionModeCoordinator modeCoordinator,
        IConfigurationService configurationService)
        : this(libraryService, sessionService, targetManager, emoteCache, objectTable, dataManager, nameNormalizer, null, null, modeCoordinator, configurationService) { }

    public GameDashboardPresenter(
        IGameLibraryService libraryService,
        IGameSessionService sessionService,
        ITargetManager targetManager,
        IEmoteCache emoteCache,
        IObjectTable objectTable,
        IDataManager dataManager,
        IPlayerNameNormalizer nameNormalizer,
        Func<IPlayerCharacter, uint>? worldIdReader = null,
        Func<uint, string>? worldNameResolver = null,
        ISessionModeCoordinator? modeCoordinator = null,
        IConfigurationService? configurationService = null) {

        this.libraryService = libraryService;
        this.sessionService = sessionService;
        this.targetManager = targetManager;
        this.emoteCache = emoteCache;
        this.objectTable = objectTable;
        this.dataManager = dataManager;
        this.nameNormalizer = nameNormalizer;
        this.modeCoordinator = modeCoordinator;
        this.configurationService = configurationService;
        this.worldIdReader = worldIdReader ?? (p => p.HomeWorld.RowId);
        this.worldNameResolver = worldNameResolver ?? this.ResolveLuminaWorldName;

        if (this.configurationService != null) {
            this.SelectedMessageLanguage = GameMessageLanguageExtensions.Parse(this.configurationService.GetConfig().GameMessageLanguage);
            this.sessionService.MessageLanguage = this.SelectedMessageLanguage;
        }

        this.sessionService.ErrorReported += this.OnErrorReported;
        this.sessionService.SessionStateChanged += this.DismissError;
    }

    private void OnErrorReported(string key) {
        this.LastErrorKey = key;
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

    public void SelectGame(GameDefinition? game) {
        if (this.CurrentState != SessionState.Inactive) return;
        this.SelectedGame = game;
    }

    public void ToggleChannel(GameChatChannel channel) {
        if (this.CurrentState != SessionState.Inactive) return;
        if (!this.SelectedChannels.Add(channel)) this.SelectedChannels.Remove(channel);
    }

    public void SetBroadcastChannel(GameChatChannel channel) {
        if (this.CurrentState != SessionState.Inactive) return;

        this.SelectedBroadcastChannel = channel;
        this.SelectedChannels.Add(channel);
    }

    public void SetMessageLanguage(GameMessageLanguage language) {
        this.SelectedMessageLanguage = language;
        this.sessionService.MessageLanguage = language;
        if (this.configurationService != null) {
            this.configurationService.GetConfig().GameMessageLanguage = language.ToCode();
            this.configurationService.Save();
        }
    }

    public void StartSession() {
        if (this.SelectedGame == null || this.SelectedChannels.Count == 0) return;

        var config = new GameSessionConfig {
            Game = this.SelectedGame,
            BroadcastChannel = this.SelectedBroadcastChannel,
            ListeningChannels = new HashSet<GameChatChannel>(this.SelectedChannels),
            MessageLanguage = this.SelectedMessageLanguage
        };

        this.sessionService.StartSession(config);
    }

    public void StopSession() {
        this.sessionService.StopSession();
    }

    public void SetVariable(string key, object value) {
        if (this.CurrentState != SessionState.Inactive) {
            this.sessionService.SetSessionVariable(key, value);
        }
        else if (this.SelectedGame != null) {
            this.SelectedGame.InitialVariables[key] = value;
            this.SaveGameConfig();
        }
    }

    public void DismissError() {
        this.LastErrorKey = string.Empty;
    }

    public void AdvanceStage() {
        this.DismissError();
        this.sessionService.AdvanceStage();
    }

    public void AddTarget() {
        var targetName = this.CurrentTargetName;
        if (!string.IsNullOrWhiteSpace(targetName)) this.sessionService.AddParticipant(targetName);
    }

    public void RemoveParticipant(string name) {
        if (!string.IsNullOrWhiteSpace(name)) this.sessionService.RemoveParticipant(name);
    }

    public void SaveGameConfig() {
        if (this.SelectedGame != null) this.libraryService.SaveGame(this.SelectedGame);
    }

    public void Dispose() {
        this.sessionService.ErrorReported -= this.OnErrorReported;
        this.sessionService.SessionStateChanged -= this.DismissError;
        this.sessionService.StopSession();
    }
}