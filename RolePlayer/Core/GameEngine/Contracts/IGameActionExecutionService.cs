namespace RolePlayer.Core.GameEngine.Contracts;

using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;

public interface IGameActionExecutionService {
    event Action<string>? BroadcastRequested;
    event Action<GameBroadcastRequest>? TargetedBroadcastRequested;
    event Action<RoundPayoutEvent>? PayoutsRecordedRequested;
    event Action<int, int>? HostDiceRollRequested;
    event Action? StageAdvanceRequested;
    event Action? GameStopRequested;
    event Action? ParticipantsChangedRequested;
    event Action? BetsChangedRequested;

    void ExecuteAll(IEnumerable<GameActionConfig> actions, GameSessionContext context);
    void Execute(GameActionConfig action, GameSessionContext context);

    void RequestBroadcast(string message);
    void RequestBroadcast(string message, MessageAudience audience, string? targetPlayer = null, GameChatChannel? sourceChannel = null);
    void RequestPayoutsRecorded(IReadOnlyList<PayoutRecord> payouts, long bankCommissionDelta = 0L);
    void RequestHostDiceRoll(int maxRoll, int count = 1);
    void RequestStageAdvance();
    void RequestGameStop();
    void RequestParticipantsChange();
    void RequestBetsChange();
    string FormatString(string input, GameSessionContext context);
}