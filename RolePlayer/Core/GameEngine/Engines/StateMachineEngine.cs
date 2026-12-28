namespace RolePlayer.Core.GameEngine.Engines;

using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;

public class StateMachineEngine : IGameEngine {
    public const int MaxAutoTransitionsPerCycle = 16;

    private IConditionEvaluatorService conditionEvaluator;
    private IGameActionExecutionService actionExecutionService;
    private IFramework framework;
    private Func<DateTime> utcNowProvider;

    private GameSessionConfig? config;
    private GameSessionContext context = new();
    private GameStage? currentStage;
    private int autoTransitionDepth = 0;

    private string[]? participantsSnapshot;
    private PlayerBet[]? activeBetsSnapshot;
    private PayoutRecord[]? lastRoundPayoutsSnapshot;
    private TimeSpan[] remainingTimersBuffer = Array.Empty<TimeSpan>();

    public string CurrentStageDescription => this.currentStage?.GmDescription ?? string.Empty;

    private Dictionary<GameModuleConfig, DateTime> activeTimers = new();
    private List<GameModuleConfig> expiredTimerBuffer = new();

    public IReadOnlyList<TimeSpan> RemainingTimers {
        get {
            if (!this.IsRunning || this.activeTimers.Count == 0) return Array.Empty<TimeSpan>();

            int count = this.activeTimers.Count;
            if (this.remainingTimersBuffer.Length != count) this.remainingTimersBuffer = new TimeSpan[count];

            var nowUtc = this.utcNowProvider();
            int index = 0;
            foreach (var targetUtc in this.activeTimers.Values) {
                this.remainingTimersBuffer[index++] = targetUtc > nowUtc ? targetUtc - nowUtc : TimeSpan.Zero;
            }

            return this.remainingTimersBuffer;
        }
    }

    public string EngineType => "StateMachineEngine";
    public bool IsRunning { get; private set; }

    public IReadOnlyList<string> Participants {
        get {
            if (this.participantsSnapshot == null)
                this.participantsSnapshot = this.context.Participants.Count == 0 ? Array.Empty<string>() : this.context.Participants.ToArray();
            return this.participantsSnapshot;
        }
    }

    public IReadOnlyList<PlayerBet> ActiveBets {
        get {
            if (this.activeBetsSnapshot == null)
                this.activeBetsSnapshot = this.context.ActiveBets.Count == 0 ? Array.Empty<PlayerBet>() : this.context.ActiveBets.ToArray();
            return this.activeBetsSnapshot;
        }
    }

    public IReadOnlyList<PayoutRecord> LastRoundPayouts {
        get {
            if (this.lastRoundPayoutsSnapshot == null)
                this.lastRoundPayoutsSnapshot = this.context.LastRoundPayouts.Count == 0 ? Array.Empty<PayoutRecord>() : this.context.LastRoundPayouts.ToArray();
            return this.lastRoundPayoutsSnapshot;
        }
    }

    public IReadOnlyDictionary<string, object> Variables => this.context.Variables;
    public string CurrentStageName => this.currentStage?.Name ?? "Unknown";

    public string NextManualStageName {
        get {
            var stage = this.currentStage;
            var stages = this.config?.Game?.Stages;
            if (stage == null || stages == null) return string.Empty;

            for (int i = 0; i < stage.Transitions.Count; i++) {
                var transition = stage.Transitions[i];
                if (!transition.TriggerType.Equals("Manual", StringComparison.OrdinalIgnoreCase)) continue;

                bool conditionMet = string.IsNullOrWhiteSpace(transition.ConditionExpression) ||
                                    this.conditionEvaluator.Evaluate(transition.ConditionExpression, this.context);
                if (!conditionMet) continue;

                var target = FindStageById(stages, transition.TargetStageId);
                if (target != null) return target.Name;
            }

            return string.Empty;
        }
    }

    public bool AllowChatRegistration { get; set; } = false;

    public GameMessageLanguage MessageLanguage {
        get => this.context.MessageLanguage;
        set => this.context.MessageLanguage = value;
    }

    public event Action<string>? BroadcastRequested;
    public event Action<GameBroadcastRequest>? TargetedBroadcastRequested;
    public event Action<RoundPayoutEvent>? PayoutsRecorded;
    public event Action<int, int>? HostDiceRollRequested;
    public event Action? GameFinished;
    public event Action? ParticipantsChanged;
    public event Action? BetsChanged;
    public event Action? StageChanged;
    public event Action<string>? ErrorReported;

    [ActivatorUtilitiesConstructor]
    public StateMachineEngine(
        IConditionEvaluatorService conditionEvaluator,
        IGameActionExecutionService actionExecutionService,
        IFramework framework)
        : this(conditionEvaluator, actionExecutionService, framework, null) { }

    public StateMachineEngine(
        IConditionEvaluatorService conditionEvaluator,
        IGameActionExecutionService actionExecutionService,
        IFramework framework,
        Func<DateTime>? utcNowProvider) {

        this.conditionEvaluator = conditionEvaluator;
        this.actionExecutionService = actionExecutionService;
        this.framework = framework;
        this.utcNowProvider = utcNowProvider ?? (() => DateTime.UtcNow);

        this.actionExecutionService.BroadcastRequested += this.OnActionBroadcastRequested;
        this.actionExecutionService.TargetedBroadcastRequested += this.OnActionTargetedBroadcastRequested;
        this.actionExecutionService.PayoutsRecordedRequested += this.OnActionPayoutsRecordedRequested;
        this.actionExecutionService.HostDiceRollRequested += this.OnActionHostDiceRollRequested;
        this.actionExecutionService.StageAdvanceRequested += this.AdvanceStage;
        this.actionExecutionService.GameStopRequested += this.Stop;
        this.actionExecutionService.ParticipantsChangedRequested += this.OnActionParticipantsChanged;
        this.actionExecutionService.BetsChangedRequested += this.OnActionBetsChanged;
    }

    private void InvalidateSnapshots() {
        this.participantsSnapshot = null;
        this.activeBetsSnapshot = null;
        this.lastRoundPayoutsSnapshot = null;
    }

    private void OnActionBroadcastRequested(string msg) => this.BroadcastRequested?.Invoke(msg);
    private void OnActionTargetedBroadcastRequested(GameBroadcastRequest req) => this.TargetedBroadcastRequested?.Invoke(req);
    private void OnActionPayoutsRecordedRequested(RoundPayoutEvent evt) => this.PayoutsRecorded?.Invoke(evt);
    private void OnActionHostDiceRollRequested(int maxRoll, int count) => this.HostDiceRollRequested?.Invoke(maxRoll, count);

    private void OnActionParticipantsChanged() {
        this.participantsSnapshot = null;
        this.ParticipantsChanged?.Invoke();
    }

    private void OnActionBetsChanged() {
        this.activeBetsSnapshot = null;
        this.lastRoundPayoutsSnapshot = null;
        this.BetsChanged?.Invoke();
    }

    public void Initialize(GameSessionConfig config) {
        this.config = config;
        this.context.BroadcastChannel = config.BroadcastChannel;
        this.context.MessageLanguage = config.MessageLanguage;
    }

    public void Start() {
        if (this.config?.Game == null || this.config.Game.Stages.Count == 0) return;

        this.context.Variables.Clear();
        this.context.Participants.Clear();
        this.context.ActiveBets.Clear();
        this.context.LastRoundPayouts.Clear();
        this.context.BroadcastChannel = this.config.BroadcastChannel;
        this.context.MessageLanguage = this.config.MessageLanguage;
        this.context.CurrentEvent = null;
        this.autoTransitionDepth = 0;
        this.InvalidateSnapshots();

        foreach (var kvp in this.config.Game.InitialVariables) this.context.Variables[kvp.Key] = kvp.Value;

        this.AllowChatRegistration = this.config.Game.AllowChatRegistration;
        this.IsRunning = true;
        this.framework.Update += this.OnFrameworkUpdate;

        this.SetStage(this.config.Game.Stages[0].Id);
    }

    public void Stop() {
        if (!this.IsRunning) return;
        this.IsRunning = false;
        this.framework.Update -= this.OnFrameworkUpdate;
        this.activeTimers.Clear();
        this.expiredTimerBuffer.Clear();
        this.context.CurrentEvent = null;
        this.autoTransitionDepth = 0;
        this.InvalidateSnapshots();
        this.GameFinished?.Invoke();
    }

    public void SetVariable(string key, object value) {
        if (string.IsNullOrWhiteSpace(key)) return;
        this.context.Variables[key] = value;
    }

    private void OnFrameworkUpdate(IFramework fw) {
        if (!this.IsRunning || this.currentStage == null || this.activeTimers.Count == 0) return;

        var originStage = this.currentStage;
        var nowUtc = this.utcNowProvider();
        this.expiredTimerBuffer.Clear();

        foreach (var kvp in this.activeTimers) {
            if (nowUtc >= kvp.Value) this.expiredTimerBuffer.Add(kvp.Key);
        }

        if (this.expiredTimerBuffer.Count == 0) return;

        var triggeredModules = this.expiredTimerBuffer.ToArray();
        this.expiredTimerBuffer.Clear();

        for (int i = 0; i < triggeredModules.Length; i++) this.activeTimers.Remove(triggeredModules[i]);

        for (int i = 0; i < triggeredModules.Length; i++) {
            var module = triggeredModules[i];
            if (!this.conditionEvaluator.EvaluateAll(module.ConditionExpressions, this.context)) continue;

            this.actionExecutionService.ExecuteAll(module.OnTriggerActions, this.context);
            this.InvalidateSnapshots();
            if (!this.IsRunning || !ReferenceEquals(this.currentStage, originStage)) return;

            if (IsRepeatingTimer(module) &&
                this.TryResolveTimerDurationSeconds(module, out int repeatDuration) &&
                repeatDuration > 0 &&
                this.conditionEvaluator.EvaluateAll(module.ConditionExpressions, this.context)) {
                this.activeTimers[module] = nowUtc.AddSeconds(repeatDuration);
            }
        }

        if (this.IsRunning && ReferenceEquals(this.currentStage, originStage)) this.EvaluateTransitions("Auto");
    }

    public void AddParticipant(string name) {
        if (string.IsNullOrWhiteSpace(name)) return;

        for (int i = 0; i < this.context.Participants.Count; i++) {
            if (this.context.Participants[i].Equals(name, StringComparison.OrdinalIgnoreCase)) return;
        }

        this.context.Participants.Add(name);
        this.participantsSnapshot = null;
        this.ParticipantsChanged?.Invoke();
    }

    public void RemoveParticipant(string name) {
        if (string.IsNullOrWhiteSpace(name)) return;
        var index = this.context.Participants.FindIndex(p => p.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (index >= 0) {
            this.context.Participants.RemoveAt(index);
            this.participantsSnapshot = null;
            bool removedBets = this.context.ActiveBets.RemoveAll(b => b.PlayerName.Equals(name, StringComparison.OrdinalIgnoreCase)) > 0;
            if (removedBets) this.activeBetsSnapshot = null;

            this.ParticipantsChanged?.Invoke();
            if (removedBets) this.BetsChanged?.Invoke();
        }
    }

    public void AdvanceStage() {
        if (this.currentStage == null) return;

        bool hasManualTransition = false;
        for (int i = 0; i < this.currentStage.Transitions.Count; i++) {
            if (this.currentStage.Transitions[i].TriggerType.Equals("Manual", StringComparison.OrdinalIgnoreCase)) {
                hasManualTransition = true;
                break;
            }
        }

        if (!hasManualTransition) {
            this.ErrorReported?.Invoke("error_no_manual_transition");
            return;
        }

        if (!this.EvaluateTransitions("Manual")) this.ErrorReported?.Invoke("error_transition_conditions_not_met");
    }

    public void ProcessEvent(GameEvent gameEvent) {
        if (!this.IsRunning || this.currentStage == null) return;

        var originStage = this.currentStage;
        this.context.CurrentEvent = gameEvent;

        if (gameEvent is ChatGameEvent helpChat &&
            helpChat.Command.Equals("!help", StringComparison.OrdinalIgnoreCase)) {
            string helpMessage = this.BuildHelpMessage();
            if (!string.IsNullOrWhiteSpace(helpMessage)) {
                this.actionExecutionService.RequestBroadcast(
                    helpMessage,
                    MessageAudience.PrivateToSender,
                    helpChat.Sender,
                    helpChat.Channel);
            }
            return;
        }

        int moduleCount = originStage.ActiveModules.Count;
        if (moduleCount > 0) {
            ulong triggeredMask = 0UL;
            List<GameModuleConfig>? overflowTriggered = null;

            for (int i = 0; i < moduleCount; i++) {
                var module = originStage.ActiveModules[i];
                if (!this.IsModuleTriggeredByEvent(module, gameEvent)) continue;
                if (!this.conditionEvaluator.EvaluateAll(module.ConditionExpressions, this.context)) continue;

                if (i < 64) triggeredMask |= 1UL << i;
                else (overflowTriggered ??= new List<GameModuleConfig>()).Add(module);
            }

            if (triggeredMask != 0UL) {
                int bitLimit = Math.Min(moduleCount, 64);
                for (int i = 0; i < bitLimit; i++) {
                    if ((triggeredMask & (1UL << i)) == 0UL) continue;

                    this.actionExecutionService.ExecuteAll(originStage.ActiveModules[i].OnTriggerActions, this.context);
                    this.InvalidateSnapshots();
                    if (!this.IsRunning || !ReferenceEquals(this.currentStage, originStage)) return;
                }
            }

            if (overflowTriggered != null) {
                for (int i = 0; i < overflowTriggered.Count; i++) {
                    this.actionExecutionService.ExecuteAll(overflowTriggered[i].OnTriggerActions, this.context);
                    this.InvalidateSnapshots();
                    if (!this.IsRunning || !ReferenceEquals(this.currentStage, originStage)) return;
                }
            }
        }

        if (this.IsRunning && ReferenceEquals(this.currentStage, originStage)) this.EvaluateTransitions("OnEvent");
    }

    public string BuildHelpMessage() {
        var game = this.config?.Game;
        if (game == null) return string.Empty;

        string raw = game.ResolveHelpText(this.context.MessageLanguage);
        return this.ResolveStringVariables(raw);
    }

    private string ResolveStringVariables(string input) {
        if (string.IsNullOrWhiteSpace(input) || !input.Contains("{Var.", StringComparison.OrdinalIgnoreCase)) return input;

        string result = input;
        foreach (var kvp in this.context.Variables) {
            if (kvp.Key.StartsWith("__", StringComparison.Ordinal)) continue;
            if (kvp.Value is not (string or ValueType)) continue;
            result = result.Replace($"{{Var.{kvp.Key}}}", kvp.Value.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        }
        return result;
    }

    private void SetStage(string stageId) {
        var stages = this.config?.Game?.Stages;
        if (stages == null) return;

        var stage = FindStageById(stages, stageId);
        if (stage == null) return;

        this.currentStage = stage;
        this.activeTimers.Clear();

        var nowUtc = this.utcNowProvider();
        for (int i = 0; i < this.currentStage.ActiveModules.Count; i++) {
            var mod = this.currentStage.ActiveModules[i];
            if (!mod.ModuleType.Equals("TimerListener", StringComparison.OrdinalIgnoreCase)) continue;
            if (this.TryResolveTimerDurationSeconds(mod, out int duration)) this.activeTimers[mod] = nowUtc.AddSeconds(duration);
        }

        this.StageChanged?.Invoke();
        this.actionExecutionService.ExecuteAll(this.currentStage.OnEnterActions, this.context);
        this.InvalidateSnapshots();
        if (!this.IsRunning || !ReferenceEquals(this.currentStage, stage)) return;

        if (this.autoTransitionDepth >= MaxAutoTransitionsPerCycle) {
            this.ErrorReported?.Invoke("error_max_auto_transitions_exceeded");
            return;
        }

        this.autoTransitionDepth++;
        try {
            this.EvaluateTransitions("Auto");
        }
        finally {
            this.autoTransitionDepth--;
        }
    }

    private bool TryResolveTimerDurationSeconds(GameModuleConfig module, out int duration) {
        duration = 0;
        if (!module.Parameters.TryGetValue("DurationSeconds", out var durStr)) return false;

        string resolvedDur = this.ResolveStringVariables(durStr);
        return int.TryParse(resolvedDur, out duration);
    }

    private static bool IsRepeatingTimer(GameModuleConfig module) {
        return module.Parameters.TryGetValue("Repeat", out var repeatStr) &&
               repeatStr.Equals("true", StringComparison.OrdinalIgnoreCase);
    }

    private bool EvaluateTransitions(string triggerType) {
        var stage = this.currentStage;
        if (stage == null) return false;

        for (int i = 0; i < stage.Transitions.Count; i++) {
            var transition = stage.Transitions[i];
            if (!transition.TriggerType.Equals(triggerType, StringComparison.OrdinalIgnoreCase)) continue;

            bool conditionMet = string.IsNullOrWhiteSpace(transition.ConditionExpression) ||
                                this.conditionEvaluator.Evaluate(transition.ConditionExpression, this.context);
            if (conditionMet) {
                this.SetStage(transition.TargetStageId);
                return true;
            }
        }

        return false;
    }

    private static GameStage? FindStageById(List<GameStage> stages, string stageId) {
        for (int i = 0; i < stages.Count; i++) {
            if (stages[i].Id.Equals(stageId, StringComparison.OrdinalIgnoreCase)) return stages[i];
        }
        return null;
    }

    private bool IsModuleTriggeredByEvent(GameModuleConfig module, GameEvent gameEvent) {
        if (gameEvent is ChatGameEvent chatEvent && module.ModuleType.Equals("ChatListener", StringComparison.OrdinalIgnoreCase)) {
            if (!module.Parameters.TryGetValue("Command", out var cmd) || string.IsNullOrWhiteSpace(cmd)) return true;

            string trimmedCmd = cmd.Trim();
            if (!trimmedCmd.Contains(' '))
                return chatEvent.Command.Equals(trimmedCmd, StringComparison.OrdinalIgnoreCase);

            return chatEvent.Message.Trim().StartsWith(trimmedCmd, StringComparison.OrdinalIgnoreCase);
        }

        if (gameEvent is DiceRollGameEvent && module.ModuleType.Equals("DiceListener", StringComparison.OrdinalIgnoreCase)) return true;

        if (gameEvent is EmoteGameEvent emoteEvent && module.ModuleType.Equals("EmoteListener", StringComparison.OrdinalIgnoreCase)) {
            if (!module.Parameters.TryGetValue("EmoteId", out var rawEmoteId) || string.IsNullOrWhiteSpace(rawEmoteId))
                return true;

            string resolvedId = this.ResolveStringVariables(rawEmoteId);
            return uint.TryParse(resolvedId, out uint expectedId) && (expectedId == 0 || emoteEvent.EmoteId == expectedId);
        }

        return false;
    }

    public bool CanHandleEvent(GameEvent gameEvent) {
        if (!this.IsRunning || this.currentStage == null || gameEvent == null) return false;

        var previousEvent = this.context.CurrentEvent;
        this.context.CurrentEvent = gameEvent;
        try {
            var modules = this.currentStage.ActiveModules;
            for (int i = 0; i < modules.Count; i++) {
                var module = modules[i];
                if (!this.IsModuleTriggeredByEvent(module, gameEvent)) continue;
                if (this.conditionEvaluator.EvaluateAll(module.ConditionExpressions, this.context)) return true;
            }
            return false;
        }
        finally {
            this.context.CurrentEvent = previousEvent;
        }
    }

    public void Dispose() {
        this.Stop();
        this.actionExecutionService.BroadcastRequested -= this.OnActionBroadcastRequested;
        this.actionExecutionService.TargetedBroadcastRequested -= this.OnActionTargetedBroadcastRequested;
        this.actionExecutionService.PayoutsRecordedRequested -= this.OnActionPayoutsRecordedRequested;
        this.actionExecutionService.HostDiceRollRequested -= this.OnActionHostDiceRollRequested;
        this.actionExecutionService.StageAdvanceRequested -= this.AdvanceStage;
        this.actionExecutionService.GameStopRequested -= this.Stop;
        this.actionExecutionService.ParticipantsChangedRequested -= this.OnActionParticipantsChanged;
        this.actionExecutionService.BetsChangedRequested -= this.OnActionBetsChanged;
    }
}