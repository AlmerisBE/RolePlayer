namespace RolePlayer.Core.GameEngine.Engines;

using Dalamud.Plugin.Services;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Linq;

public class StateMachineEngine : IGameEngine {
    private IConditionEvaluatorService conditionEvaluator;
    private IGameActionExecutionService actionExecutionService;
    private IFramework framework;

    private GameSessionConfig? config;
    private GameSessionContext context = new();
    private GameStage? currentStage;
    public string CurrentStageDescription => this.currentStage?.GmDescription ?? string.Empty;

    private Dictionary<GameModuleConfig, DateTime> activeTimers = new();
    private List<GameModuleConfig> expiredTimerBuffer = new();

    public IReadOnlyList<TimeSpan> RemainingTimers {
        get {
            if (!this.IsRunning || this.activeTimers.Count == 0) return Array.Empty<TimeSpan>();
            var now = DateTime.Now;
            return this.activeTimers.Values.Select(t => t > now ? t - now : TimeSpan.Zero).ToList();
        }
    }

    public string EngineType => "StateMachineEngine";
    public bool IsRunning { get; private set; }

    public IReadOnlyList<string> Participants => this.context.Participants.ToList();
    public IReadOnlyList<PlayerBet> ActiveBets => this.context.ActiveBets.ToList();
    public IReadOnlyList<PayoutRecord> LastRoundPayouts => this.context.LastRoundPayouts.ToList();
    public IReadOnlyDictionary<string, object> Variables => this.context.Variables;
    public string CurrentStageName => this.currentStage?.Name ?? "Unknown";

    public string NextManualStageName {
        get {
            if (this.currentStage == null || this.config?.Game == null) return string.Empty;

            var manualTransitions = this.currentStage.Transitions.Where(t => t.TriggerType.Equals("Manual", StringComparison.OrdinalIgnoreCase));

            foreach (var transition in manualTransitions) {
                if (string.IsNullOrWhiteSpace(transition.ConditionExpression) || this.conditionEvaluator.Evaluate(transition.ConditionExpression, this.context)) {
                    var target = this.config.Game.Stages.FirstOrDefault(s => s.Id.Equals(transition.TargetStageId, StringComparison.OrdinalIgnoreCase));
                    if (target != null) return target.Name;
                }
            }

            return string.Empty;
        }
    }

    public bool AllowChatRegistration { get; set; } = false;

    public event Action<string>? BroadcastRequested;
    public event Action? GameFinished;
    public event Action? ParticipantsChanged;
    public event Action? BetsChanged;
    public event Action? StageChanged;
    public event Action<string>? ErrorReported;

    public StateMachineEngine(IConditionEvaluatorService conditionEvaluator, IGameActionExecutionService actionExecutionService, IFramework framework) {
        this.conditionEvaluator = conditionEvaluator;
        this.actionExecutionService = actionExecutionService;
        this.framework = framework;

        this.actionExecutionService.BroadcastRequested += this.OnActionBroadcastRequested;
        this.actionExecutionService.StageAdvanceRequested += this.AdvanceStage;
        this.actionExecutionService.GameStopRequested += this.Stop;
        this.actionExecutionService.ParticipantsChangedRequested += this.OnActionParticipantsChanged;
        this.actionExecutionService.BetsChangedRequested += this.OnActionBetsChanged;
    }

    private void OnActionBroadcastRequested(string msg) => this.BroadcastRequested?.Invoke(msg);
    private void OnActionParticipantsChanged() => this.ParticipantsChanged?.Invoke();
    private void OnActionBetsChanged() => this.BetsChanged?.Invoke();

    public void Initialize(GameSessionConfig config) {
        this.config = config;
    }

    public void Start() {
        if (this.config?.Game == null || this.config.Game.Stages.Count == 0) return;

        this.context.Variables.Clear();
        this.context.Participants.Clear();
        this.context.ActiveBets.Clear();
        this.context.LastRoundPayouts.Clear();

        foreach (var kvp in this.config.Game.InitialVariables) this.context.Variables[kvp.Key] = kvp.Value;

        this.AllowChatRegistration = this.config.Game.AllowChatRegistration;
        this.IsRunning = true;
        this.framework.Update += this.OnFrameworkUpdate;

        this.SetStage(this.config.Game.Stages.First().Id);
    }

    public void Stop() {
        if (!this.IsRunning) return;
        this.IsRunning = false;
        this.framework.Update -= this.OnFrameworkUpdate;
        this.activeTimers.Clear();
        this.expiredTimerBuffer.Clear();
        this.GameFinished?.Invoke();
    }

    public void SetVariable(string key, object value) {
        if (string.IsNullOrWhiteSpace(key)) return;
        this.context.Variables[key] = value;
    }

    private void OnFrameworkUpdate(IFramework fw) {
        if (!this.IsRunning || this.currentStage == null || this.activeTimers.Count == 0) return;

        var now = DateTime.Now;
        this.expiredTimerBuffer.Clear();

        foreach (var kvp in this.activeTimers)
            if (now >= kvp.Value) this.expiredTimerBuffer.Add(kvp.Key);

        if (this.expiredTimerBuffer.Count == 0) return;

        var triggeredModules = this.expiredTimerBuffer.ToArray();
        this.expiredTimerBuffer.Clear();

        foreach (var module in triggeredModules) this.activeTimers.Remove(module);

        foreach (var module in triggeredModules) {
            if (!this.conditionEvaluator.EvaluateAll(module.ConditionExpressions, this.context)) continue;
            this.actionExecutionService.ExecuteAll(module.OnTriggerActions, this.context);
        }

        this.EvaluateTransitions("Auto");
    }

    public void AddParticipant(string name) {
        if (string.IsNullOrWhiteSpace(name)) return;
        if (!this.context.Participants.Contains(name, StringComparer.OrdinalIgnoreCase)) {
            this.context.Participants.Add(name);
            this.ParticipantsChanged?.Invoke();
        }
    }

    public void RemoveParticipant(string name) {
        if (string.IsNullOrWhiteSpace(name)) return;
        var index = this.context.Participants.FindIndex(p => p.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (index >= 0) {
            this.context.Participants.RemoveAt(index);
            bool removedBets = this.context.ActiveBets.RemoveAll(b => b.PlayerName.Equals(name, StringComparison.OrdinalIgnoreCase)) > 0;
            this.ParticipantsChanged?.Invoke();
            if (removedBets) this.BetsChanged?.Invoke();
        }
    }

    public void AdvanceStage() {
        if (this.currentStage == null) return;

        var manualTransitions = this.currentStage.Transitions.Where(t => t.TriggerType.Equals("Manual", StringComparison.OrdinalIgnoreCase)).ToList();

        if (manualTransitions.Count == 0) {
            this.ErrorReported?.Invoke("error_no_manual_transition");
            return;
        }

        if (!this.EvaluateTransitions("Manual")) this.ErrorReported?.Invoke("error_transition_conditions_not_met");
    }

    public void ProcessEvent(GameEvent gameEvent) {
        if (!this.IsRunning || this.currentStage == null) return;

        this.context.CurrentEvent = gameEvent;

        var triggeredModules = new List<GameModuleConfig>();

        foreach (var module in this.currentStage.ActiveModules) {
            if (!this.IsModuleTriggeredByEvent(module, gameEvent)) continue;

            if (this.conditionEvaluator.EvaluateAll(module.ConditionExpressions, this.context))
                triggeredModules.Add(module);
        }

        foreach (var module in triggeredModules) this.actionExecutionService.ExecuteAll(module.OnTriggerActions, this.context);

        this.EvaluateTransitions("OnEvent");
    }

    private string ResolveStringVariables(string input) {
        if (string.IsNullOrWhiteSpace(input)) return input;
        string result = input;
        foreach (var kvp in this.context.Variables)
            result = result.Replace($"{{Var.{kvp.Key}}}", kvp.Value?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
        return result;
    }

    private void SetStage(string stageId) {
        var stage = this.config?.Game?.Stages.FirstOrDefault(s => s.Id.Equals(stageId, StringComparison.OrdinalIgnoreCase));
        if (stage == null) return;

        this.currentStage = stage;
        this.activeTimers.Clear();

        var timerModules = this.currentStage.ActiveModules.Where(m => m.ModuleType.Equals("TimerListener", StringComparison.OrdinalIgnoreCase));
        foreach (var mod in timerModules) {
            if (mod.Parameters.TryGetValue("DurationSeconds", out var durStr)) {
                string resolvedDur = this.ResolveStringVariables(durStr);
                if (int.TryParse(resolvedDur, out int duration)) this.activeTimers[mod] = DateTime.Now.AddSeconds(duration);
            }
        }

        this.StageChanged?.Invoke();
        this.actionExecutionService.ExecuteAll(this.currentStage.OnEnterActions, this.context);
        this.EvaluateTransitions("Auto");
    }

    private bool EvaluateTransitions(string triggerType) {
        if (this.currentStage == null) return false;
        var transitions = this.currentStage.Transitions.Where(t => t.TriggerType.Equals(triggerType, StringComparison.OrdinalIgnoreCase)).ToList();

        foreach (var transition in transitions) {
            if (string.IsNullOrWhiteSpace(transition.ConditionExpression) || this.conditionEvaluator.Evaluate(transition.ConditionExpression, this.context)) {
                this.SetStage(transition.TargetStageId);
                return true;
            }
        }

        return false;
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

    public void Dispose() {
        this.Stop();
        this.actionExecutionService.BroadcastRequested -= this.OnActionBroadcastRequested;
        this.actionExecutionService.StageAdvanceRequested -= this.AdvanceStage;
        this.actionExecutionService.GameStopRequested -= this.Stop;
        this.actionExecutionService.ParticipantsChangedRequested -= this.OnActionParticipantsChanged;
        this.actionExecutionService.BetsChangedRequested -= this.OnActionBetsChanged;
    }
}