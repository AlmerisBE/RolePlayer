namespace RolePlayer.Core.GameEngine.Contracts;

using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;

public interface IGameEngine : IDisposable {
    string EngineType { get; }
    bool IsRunning { get; }
    IReadOnlyList<string> Participants { get; }
    IReadOnlyList<PlayerBet> ActiveBets { get; }
    IReadOnlyList<PayoutRecord> LastRoundPayouts { get; }
    IReadOnlyDictionary<string, object> Variables { get; }
    string CurrentStageName { get; }
    string NextManualStageName { get; }
    bool AllowChatRegistration { get; set; }

    event Action<string>? BroadcastRequested;
    event Action<GameBroadcastRequest>? TargetedBroadcastRequested;
    event Action<RoundPayoutEvent>? PayoutsRecorded;
    event Action<int, int>? HostDiceRollRequested;
    event Action? GameFinished;
    event Action? ParticipantsChanged;
    event Action? BetsChanged;
    event Action? StageChanged;
    event Action<string>? ErrorReported;

    void Initialize(GameSessionConfig config);
    void Start();
    void Stop();
    void ProcessEvent(GameEvent gameEvent);
    bool CanHandleEvent(GameEvent gameEvent);

    void AddParticipant(string name);
    void RemoveParticipant(string name);
    void AdvanceStage();
    string CurrentStageDescription { get; }
    GameMessageLanguage MessageLanguage { get; set; }
    void SetVariable(string key, object value);
    string BuildHelpMessage();
    IReadOnlyList<TimeSpan> RemainingTimers { get; }
}