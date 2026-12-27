namespace RolePlayer.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public class GameActionExecutionService : IGameActionExecutionService {
    public event Action<string>? BroadcastRequested;
    public event Action<GameBroadcastRequest>? TargetedBroadcastRequested;
    public event Action<RoundPayoutEvent>? PayoutsRecordedRequested;
    public event Action<int, int>? HostDiceRollRequested;
    public event Action? StageAdvanceRequested;
    public event Action? GameStopRequested;
    public event Action? ParticipantsChangedRequested;
    public event Action? BetsChangedRequested;

    private Dictionary<string, IGameActionHandler> handlers;

    public GameActionExecutionService(IEnumerable<IGameActionHandler> actionHandlers) {
        this.handlers = actionHandlers.ToDictionary(h => h.ActionType, StringComparer.OrdinalIgnoreCase);
    }

    public void ExecuteAll(IEnumerable<GameActionConfig> actions, GameSessionContext context) {
        if (actions == null) return;

        foreach (var action in actions) this.Execute(action, context);
    }

    public void Execute(GameActionConfig action, GameSessionContext context) {
        if (action == null || string.IsNullOrWhiteSpace(action.ActionType)) return;

        if (this.handlers.TryGetValue(action.ActionType, out var handler))
            handler.Execute(action, context, this);
    }

    public void RequestBroadcast(string message) {
        this.RequestBroadcast(message, MessageAudience.Public, null, null);
    }

    public void RequestBroadcast(string message, MessageAudience audience, string? targetPlayer = null, GameChatChannel? sourceChannel = null) {
        this.BroadcastRequested?.Invoke(message);
        this.TargetedBroadcastRequested?.Invoke(new GameBroadcastRequest {
            Message = message,
            Audience = audience,
            TargetPlayer = targetPlayer ?? string.Empty,
            SourceChannel = sourceChannel
        });
    }

    public void RequestPayoutsRecorded(IReadOnlyList<PayoutRecord> payouts, long bankCommissionDelta = 0L) {
        if ((payouts == null || payouts.Count == 0) && bankCommissionDelta == 0L) return;

        this.PayoutsRecordedRequested?.Invoke(new RoundPayoutEvent {
            Payouts = payouts ?? Array.Empty<PayoutRecord>(),
            BankCommissionDelta = bankCommissionDelta,
            RecordedAtUtc = DateTime.UtcNow
        });
    }

    public void RequestHostDiceRoll(int maxRoll, int count = 1) {
        this.HostDiceRollRequested?.Invoke(maxRoll, count);
    }

    public void RequestStageAdvance() => this.StageAdvanceRequested?.Invoke();
    public void RequestGameStop() => this.GameStopRequested?.Invoke();
    public void RequestParticipantsChange() => this.ParticipantsChangedRequested?.Invoke();
    public void RequestBetsChange() => this.BetsChangedRequested?.Invoke();

    public string FormatString(string input, GameSessionContext context) {
        if (string.IsNullOrEmpty(input) || !input.Contains('{')) return input;

        string result = input;

        if (context.CurrentEvent != null && result.Contains("{Event.", StringComparison.OrdinalIgnoreCase)) {
            result = result.Replace("{Event.Sender}", context.CurrentEvent.Sender, StringComparison.OrdinalIgnoreCase);

            if (context.CurrentEvent is ChatGameEvent chat) {
                result = result.Replace("{Event.Message}", chat.Message, StringComparison.OrdinalIgnoreCase);
                result = result.Replace("{Event.Command}", chat.Command, StringComparison.OrdinalIgnoreCase);
                result = result.Replace("{Event.Args}", chat.RawArguments, StringComparison.OrdinalIgnoreCase);
                result = result.Replace("{Event.Arg1}", chat.GetArgument(1), StringComparison.OrdinalIgnoreCase);
                result = result.Replace("{Event.Arg2}", chat.GetArgument(2), StringComparison.OrdinalIgnoreCase);
                result = result.Replace("{Event.Arg3}", chat.GetArgument(3), StringComparison.OrdinalIgnoreCase);
            }
            else if (context.CurrentEvent is DiceRollGameEvent dice) {
                result = result.Replace("{Event.Roll}", dice.Roll.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
                result = result.Replace("{Event.MaxRoll}", dice.MaxRoll.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
            }
        }

        if (result.Contains("{Participants.Count}", StringComparison.OrdinalIgnoreCase))
            result = result.Replace("{Participants.Count}", context.Participants.Count.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);

        if (result.Contains("{Bets.Count}", StringComparison.OrdinalIgnoreCase))
            result = result.Replace("{Bets.Count}", context.ActiveBets.Count.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);

        if (result.Contains("{Bets.Pool}", StringComparison.OrdinalIgnoreCase))
            result = result.Replace("{Bets.Pool}", context.TotalPoolAmount.ToString("N0", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);

        if (result.Contains("{Var.", StringComparison.OrdinalIgnoreCase)) {
            foreach (var kvp in context.Variables) {
                if (kvp.Key.StartsWith("__", StringComparison.Ordinal)) continue;
                if (kvp.Value is not (string or ValueType)) continue;
                result = result.Replace($"{{Var.{kvp.Key}}}", kvp.Value.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            }
        }

        return result;
    }
}