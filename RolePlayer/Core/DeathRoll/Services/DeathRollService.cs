namespace RolePlayer.Core.DeathRoll.Services;

using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.DeathRoll.Contracts;
using RolePlayer.Core.DeathRoll.Models;
using RolePlayer.Core.Emotes.Contracts;
using System;

public class DeathRollService : IDeathRollService, IDisposable {
    private const int ExpirationCheckIntervalFrames = 60;

    private IDiceRollFeed diceRollFeed;
    private IDiceCommandExecutor diceExecutor;
    private IConfigurationService configService;
    private ITargetStateProvider targetStateProvider;
    private IFramework framework;
    private Func<DateTime> utcNowProvider;

    private int frameCounter = 0;
    private bool isDisposed = false;

    public DeathRollSnapshot? CurrentState { get; private set; }
    public event Action<DeathRollSnapshot?>? StateChanged;

    public int DefaultMaxRoll {
        get {
            var hudConfig = this.configService.GetConfig().MiniHud;
            int configured = hudConfig?.DeathRollDefaultMax ?? 999;
            return Math.Clamp(configured, 2, 999);
        }
    }

    [ActivatorUtilitiesConstructor]
    public DeathRollService(
        IDiceRollFeed diceRollFeed,
        IDiceCommandExecutor diceExecutor,
        IConfigurationService configService,
        ITargetStateProvider targetStateProvider,
        IFramework framework)
        : this(diceRollFeed, diceExecutor, configService, targetStateProvider, framework, null) { }

    public DeathRollService(
        IDiceRollFeed diceRollFeed,
        IDiceCommandExecutor diceExecutor,
        IConfigurationService configService,
        ITargetStateProvider targetStateProvider,
        IFramework framework,
        Func<DateTime>? utcNowProvider) {

        this.diceRollFeed = diceRollFeed;
        this.diceExecutor = diceExecutor;
        this.configService = configService;
        this.targetStateProvider = targetStateProvider;
        this.framework = framework;
        this.utcNowProvider = utcNowProvider ?? (() => DateTime.UtcNow);

        this.configService.ProfileLoaded += this.OnProfileLoaded;
        this.diceRollFeed.DiceRolled += this.OnDiceRolled;
        this.framework.Update += this.OnFrameworkUpdate;
    }

    private void OnProfileLoaded() => this.Reset();

    public void RollNext() {
        var state = this.CurrentState;
        if (state != null && this.IsExpired(state, this.utcNowProvider())) {
            this.Reset();
            state = null;
        }

        if (state == null || state.IsGameOver) {
            this.diceExecutor.ExecuteRandom(this.DefaultMaxRoll);
            return;
        }

        this.diceExecutor.ExecuteRandom(state.NextRollLimit);
    }

    public void StartNewRoll(int? customMax = null) {
        int limit = Math.Clamp(customMax ?? this.DefaultMaxRoll, 2, 999);
        this.Reset();
        this.diceExecutor.ExecuteRandom(limit);
    }

    public void Reset() {
        if (this.CurrentState == null) return;

        this.CurrentState = null;
        this.frameCounter = 0;
        this.StateChanged?.Invoke(null);
    }

    private void OnFrameworkUpdate(IFramework fw) {
        if (this.CurrentState == null) return;

        this.frameCounter++;
        if (this.frameCounter < ExpirationCheckIntervalFrames) return;
        this.frameCounter = 0;

        if (this.IsExpired(this.CurrentState, this.utcNowProvider())) this.Reset();
    }

    private void OnDiceRolled(DiceRollObservation observation) {
        if (observation.Roll < 0 || observation.MaxRoll < 2 || observation.MaxRoll > 999 || observation.Roll > observation.MaxRoll) return;

        DateTime nowUtc = this.utcNowProvider();
        var previous = this.CurrentState;

        if (previous != null && this.IsExpired(previous, nowUtc)) previous = null;

        bool isTarget = this.IsCurrentTarget(observation.SenderName);

        if (previous == null || previous.IsGameOver) {
            this.ApplyRoll(observation, 1, observation.IsLocalPlayer, nowUtc);
            return;
        }

        if (observation.MaxRoll == previous.NextRollLimit) {
            int nextTurn = previous.TurnCount + 1;
            bool participated = previous.LocalPlayerParticipated || observation.IsLocalPlayer;
            this.ApplyRoll(observation, nextTurn, participated, nowUtc);
            return;
        }

        if (observation.IsLocalPlayer || isTarget) {
            this.ApplyRoll(observation, 1, observation.IsLocalPlayer, nowUtc);
            return;
        }

        if (!previous.LocalPlayerParticipated && previous.TurnCount <= 1)
            this.ApplyRoll(observation, 1, false, nowUtc);
    }

    private void ApplyRoll(DiceRollObservation observation, int turnCount, bool localParticipated, DateTime nowUtc) {
        bool isGameOver = observation.Roll <= 1;
        int nextLimit = isGameOver ? this.DefaultMaxRoll : Math.Clamp(observation.Roll, 2, 999);

        this.CurrentState = new DeathRollSnapshot {
            LastRollerName = observation.SenderName,
            IsLastRollerLocalPlayer = observation.IsLocalPlayer,
            LastRoll = observation.Roll,
            CurrentMaxRoll = observation.MaxRoll,
            NextRollLimit = nextLimit,
            TurnCount = turnCount,
            IsGameOver = isGameOver,
            LocalPlayerParticipated = localParticipated,
            UpdatedAtUtc = nowUtc
        };

        this.StateChanged?.Invoke(this.CurrentState);
    }

    private bool IsExpired(DeathRollSnapshot snapshot, DateTime nowUtc) {
        var hudConfig = this.configService.GetConfig().MiniHud;
        int timeoutMinutes = Math.Clamp(hudConfig?.DeathRollTimeoutMinutes ?? 5, 1, 60);
        return (nowUtc - snapshot.UpdatedAtUtc).TotalMinutes >= timeoutMinutes;
    }

    private bool IsCurrentTarget(string senderName) {
        if (string.IsNullOrWhiteSpace(senderName)) return false;

        string targetName = this.targetStateProvider.ResolveCurrentTargetName();
        if (string.IsNullOrWhiteSpace(targetName)) return false;

        if (targetName.Equals(senderName, StringComparison.OrdinalIgnoreCase)) return true;

        ReadOnlySpan<char> senderBase = ExtractBaseName(senderName);
        ReadOnlySpan<char> targetBase = ExtractBaseName(targetName);
        return senderBase.Equals(targetBase, StringComparison.OrdinalIgnoreCase);
    }

    private static ReadOnlySpan<char> ExtractBaseName(string fullName) {
        int separatorIndex = fullName.IndexOf('@');
        return separatorIndex > 0 ? fullName.AsSpan(0, separatorIndex) : fullName.AsSpan();
    }

    public void Dispose() {
        if (this.isDisposed) return;
        this.isDisposed = true;

        this.framework.Update -= this.OnFrameworkUpdate;
        this.diceRollFeed.DiceRolled -= this.OnDiceRolled;
        this.configService.ProfileLoaded -= this.OnProfileLoaded;
    }
}