namespace RolePlayer.Core.GameEngine.Contracts;

using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;

public interface ICasinoSessionService : IDisposable {
    bool IsOpen { get; }
    GameChatChannel PublicBroadcastChannel { get; set; }
    HashSet<GameChatChannel> ListeningChannels { get; }
    bool PreferPrivateTells { get; set; }
    bool FallbackToPublicOnTellFailure { get; set; }
    GameMessageLanguage MessageLanguage { get; set; }

    IReadOnlyList<CasinoTableInstance> Tables { get; }
    IReadOnlyDictionary<string, Guid> PlayerSeatedTables { get; }
    IReadOnlyList<string> TellWarnings { get; }

    event Action? StateChanged;
    event Action<string>? ErrorReported;

    bool OpenCasino(GameChatChannel publicChannel, IEnumerable<GameChatChannel> listeningChannels);
    void CloseCasino();

    CasinoTableInstance? AddTable(GameDefinition game, string? requestedAlias = null);
    bool RemoveTable(Guid tableId);
    bool UpdateTableGame(Guid tableId, GameDefinition game);
    bool UpdateTableAlias(Guid tableId, string newAlias);

    bool StartTable(Guid tableId);
    void PauseTable(Guid tableId);
    void ResumeTable(Guid tableId);
    void StopTable(Guid tableId);
    void AdvanceTableStage(Guid tableId);
    void SetTableVariable(Guid tableId, string key, object value);

    void AssignPlayerToTable(string playerName, Guid tableId);
    void UnseatPlayer(string playerName);
    string? GetPlayerActiveTableAlias(string playerName);
    IReadOnlyList<string> GetSeatedPlayersForTable(Guid tableId);

    void SettlePlayer(string playerName, bool sendTellRecap = true);
    void DismissTellWarnings();

    string BuildAdvertisementMessage(string? customIntro = null);
    bool BroadcastAdvertisement(string? customIntro = null, GameChatChannel channel = GameChatChannel.Shout);
}
