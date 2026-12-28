namespace RolePlayer.Core.GameEngine.Contracts;

using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;

public interface IGameSessionService : IDisposable {
    event Action? SessionStateChanged;
    event Action<string>? ErrorReported;

    SessionState CurrentState { get; }
    GameSessionConfig? CurrentConfig { get; }
    IReadOnlyList<string> Participants { get; }
    IReadOnlyList<PlayerBet> ActiveBets { get; }
    IReadOnlyList<PayoutRecord> LastRoundPayouts { get; }
    IReadOnlyDictionary<string, object> SessionVariables { get; }

    bool StartSession(GameSessionConfig config);
    void StopSession();

    string CurrentStageName { get; }
    string NextManualStageName { get; }
    string CurrentStageDescription { get; }
    bool AllowChatRegistration { get; set; }
    GameMessageLanguage MessageLanguage { get; set; }
    void AddParticipant(string name);
    void RemoveParticipant(string name);
    void AdvanceStage();
    void SetSessionVariable(string key, object value);
    IReadOnlyList<TimeSpan> RemainingTimers { get; }
}