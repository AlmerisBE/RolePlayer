namespace RolePlayer.Core.GameEngine.Services;

using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Generic;
using System.Linq;

public class GameSessionService : IGameSessionService {
    private ILoggerService logger;
    private IGameEngineFactory engineFactory;
    private IEnumerable<IGameEventWatcher> eventWatchers;
    private IGameEngine? activeEngine;
    private IChatBroadcaster chatBroadcaster;
    private ISessionModeCoordinator? modeCoordinator;

    public event Action? SessionStateChanged;
    public event Action<string>? ErrorReported;

    public SessionState CurrentState { get; private set; } = SessionState.Inactive;
    public GameSessionConfig? CurrentConfig { get; private set; }

    [ActivatorUtilitiesConstructor]
    public GameSessionService(
        ILoggerService logger,
        IGameEngineFactory engineFactory,
        IEnumerable<IGameEventWatcher> eventWatchers,
        IChatBroadcaster chatBroadcaster,
        ISessionModeCoordinator modeCoordinator)
        : this(logger, engineFactory, eventWatchers, chatBroadcaster) {
        this.modeCoordinator = modeCoordinator;
    }

    public GameSessionService(
        ILoggerService logger,
        IGameEngineFactory engineFactory,
        IEnumerable<IGameEventWatcher> eventWatchers,
        IChatBroadcaster chatBroadcaster) {

        this.logger = logger;
        this.engineFactory = engineFactory;
        this.eventWatchers = eventWatchers;
        this.chatBroadcaster = chatBroadcaster;
    }

    public IReadOnlyList<string> Participants => this.activeEngine?.Participants ?? Array.Empty<string>();
    public IReadOnlyList<PlayerBet> ActiveBets => this.activeEngine?.ActiveBets ?? Array.Empty<PlayerBet>();
    public IReadOnlyList<PayoutRecord> LastRoundPayouts => this.activeEngine?.LastRoundPayouts ?? Array.Empty<PayoutRecord>();
    private static readonly IReadOnlyDictionary<string, object> EmptyVariables = new Dictionary<string, object>();
    public IReadOnlyDictionary<string, object> SessionVariables => this.activeEngine?.Variables ?? EmptyVariables;
    public IReadOnlyList<TimeSpan> RemainingTimers => this.activeEngine?.RemainingTimers ?? Array.Empty<TimeSpan>();

    public string CurrentStageName => this.activeEngine?.CurrentStageName ?? string.Empty;
    public string NextManualStageName => this.activeEngine?.NextManualStageName ?? string.Empty;
    public string CurrentStageDescription => this.activeEngine?.CurrentStageDescription ?? string.Empty;

    public bool AllowChatRegistration {
        get => this.activeEngine?.AllowChatRegistration ?? false;
        set {
            if (this.activeEngine != null) {
                this.activeEngine.AllowChatRegistration = value;
                foreach (var watcher in this.eventWatchers) watcher.RestrictToParticipants = !value;
            }
        }
    }

    private GameMessageLanguage messageLanguage = GameMessageLanguage.English;
    public GameMessageLanguage MessageLanguage {
        get => this.activeEngine?.MessageLanguage ?? this.messageLanguage;
        set {
            this.messageLanguage = value;
            if (this.activeEngine != null) this.activeEngine.MessageLanguage = value;
        }
    }

    public bool StartSession(GameSessionConfig config) {
        if (this.CurrentState != SessionState.Inactive && this.CurrentState != SessionState.Finished) {
            this.logger.Warning("Attempted to start a game session while another is already active.");
            return false;
        }

        if (this.modeCoordinator != null && !this.modeCoordinator.TryAcquireSolo()) {
            this.logger.Warning("Attempted to start a Solo game session while Casino mode is open.");
            this.ErrorReported?.Invoke("error_casino_active");
            return false;
        }

        if (config == null || config.Game == null) {
            this.modeCoordinator?.ReleaseSolo();
            this.logger.Warning("Attempted to start a game session with a missing or invalid GameDefinition.");
            return false;
        }

        if (!config.ListeningChannels.Any()) {
            this.modeCoordinator?.ReleaseSolo();
            this.logger.Warning("Attempted to start a game session without defining any listening channels.");
            return false;
        }

        this.activeEngine = this.engineFactory.CreateEngine("StateMachineEngine");
        if (this.activeEngine == null) {
            this.modeCoordinator?.ReleaseSolo();
            this.logger.Error("Failed to resolve universal StateMachineEngine.");
            return false;
        }

        this.CurrentConfig = config;
        this.CurrentState = SessionState.WaitingForPlayers;

        try {
            this.activeEngine.GameFinished += this.OnGameFinished;
            this.activeEngine.TargetedBroadcastRequested += this.OnTargetedBroadcastRequested;
            this.activeEngine.ParticipantsChanged += this.OnParticipantsChanged;
            this.activeEngine.BetsChanged += this.OnBetsChanged;
            this.activeEngine.ErrorReported += this.OnErrorReported;
            this.activeEngine.Initialize(config);

            foreach (var watcher in this.eventWatchers) {
                watcher.ClearParticipants();
                watcher.EventFired += this.OnGameEventFired;
                watcher.Start();
            }

            this.activeEngine.Start();

            foreach (var watcher in this.eventWatchers) watcher.RestrictToParticipants = !this.activeEngine.AllowChatRegistration;

            this.logger.Info($"Started new game session: {config.Game.Name}.");
            this.SessionStateChanged?.Invoke();
            return true;
        }
        catch (Exception ex) {
            this.logger.Error(ex, $"Failed to start game session '{config.Game.Name}'. Rolling back session state.");
            this.TeardownSession(SessionState.Inactive);
            return false;
        }
    }

    public void StopSession() {
        if (this.CurrentState == SessionState.Inactive) return;
        this.TeardownSession(SessionState.Inactive);
        this.logger.Info("Game session has been stopped.");
    }

    private void TeardownSession(SessionState targetState) {
        this.chatBroadcaster.ClearQueue();

        foreach (var watcher in this.eventWatchers) {
            watcher.EventFired -= this.OnGameEventFired;
            watcher.ClearParticipants();
            watcher.Stop();
        }

        if (this.activeEngine != null) {
            this.activeEngine.GameFinished -= this.OnGameFinished;
            this.activeEngine.TargetedBroadcastRequested -= this.OnTargetedBroadcastRequested;
            this.activeEngine.ParticipantsChanged -= this.OnParticipantsChanged;
            this.activeEngine.BetsChanged -= this.OnBetsChanged;
            this.activeEngine.ErrorReported -= this.OnErrorReported;
            this.activeEngine.Stop();
            this.activeEngine.Dispose();
            this.activeEngine = null;
        }

        this.CurrentState = targetState;
        this.CurrentConfig = null;
        this.modeCoordinator?.ReleaseSolo();
        this.SessionStateChanged?.Invoke();
    }

    private void OnErrorReported(string errorKey) => this.ErrorReported?.Invoke(errorKey);
    private void OnBetsChanged() => this.SessionStateChanged?.Invoke();

    public void SetSessionVariable(string key, object value) {
        if (this.activeEngine != null) this.activeEngine.SetVariable(key, value);
    }

    private void OnTargetedBroadcastRequested(GameBroadcastRequest request) {
        if (this.CurrentConfig == null || request == null) return;

        bool useTell = !string.IsNullOrWhiteSpace(request.TargetPlayer) &&
                       (request.Audience == MessageAudience.PrivateToSender ||
                        (request.Audience == MessageAudience.ReplyToSource && request.SourceChannel == GameChatChannel.Tell));

        if (useTell && this.CurrentConfig.ListeningChannels.Contains(GameChatChannel.Tell)) {
            this.chatBroadcaster.SendTell(request.TargetPlayer, request.Message, this.CurrentConfig.BroadcastChannel);
        }
        else {
            this.chatBroadcaster.Broadcast(request.Message, this.CurrentConfig.BroadcastChannel);
        }
    }

    private void OnGameEventFired(GameEvent gameEvent) {
        if (this.CurrentConfig != null && gameEvent is ChatGameEvent chatEvent)
            if (!this.CurrentConfig.ListeningChannels.Contains(chatEvent.Channel)) return;

        this.activeEngine?.ProcessEvent(gameEvent);
    }

    private void OnGameFinished() {
        if (this.CurrentState == SessionState.Inactive || this.CurrentState == SessionState.Finished) return;
        this.TeardownSession(SessionState.Finished);
        this.logger.Info("Game session has finished.");
    }

    private void OnParticipantsChanged() {
        foreach (var watcher in this.eventWatchers) watcher.SetParticipants(this.Participants);
        this.SessionStateChanged?.Invoke();
    }

    public void AddParticipant(string name) {
        if (this.activeEngine != null) this.activeEngine.AddParticipant(name);
    }

    public void RemoveParticipant(string name) {
        if (this.activeEngine != null) this.activeEngine.RemoveParticipant(name);
    }

    public void AdvanceStage() {
        if (this.activeEngine != null) this.activeEngine.AdvanceStage();
    }

    public void Dispose() => this.StopSession();
}