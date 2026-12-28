namespace RolePlayer.UI.GameDashboard.Contracts;

using RolePlayer.Core.Emotes.Models;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;

public interface IGameDashboardPresenter : IDisposable {
    IReadOnlyList<GameDefinition> AvailableGames { get; }
    IReadOnlyList<EnrichedEmote> EmotesCache { get; }
    GameDefinition? SelectedGame { get; }
    GameChatChannel SelectedBroadcastChannel { get; }
    HashSet<GameChatChannel> SelectedChannels { get; }
    SessionState CurrentState { get; }
    IReadOnlyList<string> Participants { get; }
    IReadOnlyList<PlayerBet> ActiveBets { get; }
    IReadOnlyList<PayoutRecord> LastRoundPayouts { get; }
    long TotalBetPool { get; }
    IReadOnlyDictionary<string, object> ActiveVariables { get; }
    IReadOnlyList<TimeSpan> RemainingTimers { get; }
    string CurrentStageName { get; }
    string NextManualStageName { get; }
    string CurrentStageDescription { get; }
    string CurrentTargetName { get; }
    string LastErrorKey { get; }
    bool IsCasinoActive { get; }
    bool AllowChatRegistration { get; set; }
    GameMessageLanguage SelectedMessageLanguage { get; }

    void SelectGame(GameDefinition? game);
    void ToggleChannel(GameChatChannel channel);
    void SetBroadcastChannel(GameChatChannel channel);
    void SetMessageLanguage(GameMessageLanguage language);
    void StartSession();
    void StopSession();
    void SetVariable(string key, object value);
    void DismissError();
    void AdvanceStage();
    void AddTarget();
    void RemoveParticipant(string name);
    void SaveGameConfig();
}