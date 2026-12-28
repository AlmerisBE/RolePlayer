namespace RolePlayer.UI.GameDashboard.Contracts;

using RolePlayer.Core.Emotes.Models;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;

public enum CasinoPlayerSortColumn {
    StatusThenBalance,
    Name,
    Balance,
    Status
}

public interface ICasinoDashboardPresenter : IDisposable {
    bool IsCasinoOpen { get; }
    bool IsSoloActive { get; }
    bool ShowCloseConfirmation { get; }

    GameChatChannel PublicBroadcastChannel { get; }
    HashSet<GameChatChannel> ListeningChannels { get; }
    bool PreferPrivateTells { get; set; }
    bool FallbackToPublicOnTellFailure { get; set; }
    bool SendTellOnSettlement { get; set; }
    GameMessageLanguage MessageLanguage { get; set; }

    string AdvertisementIntro { get; set; }
    GameChatChannel AdvertisementChannel { get; set; }
    string AdvertisementPreview { get; }
    bool HasActiveTables { get; }

    IReadOnlyList<GameDefinition> AvailableGames { get; }
    IReadOnlyList<EnrichedEmote> EmotesCache { get; }
    IReadOnlyList<CasinoTableInstance> Tables { get; }
    Guid? SelectedTableId { get; }
    CasinoTableInstance? SelectedTable { get; }

    CasinoBankSummary BankSummary { get; }
    IReadOnlyList<CasinoPlayerAccount> FilteredAccounts { get; }
    string? SelectedPlayerName { get; }
    CasinoPlayerAccount? SelectedPlayerAccount { get; }
    string PlayerSearchFilter { get; set; }
    CasinoPlayerStatus? PlayerStatusFilter { get; set; }
    CasinoPlayerSortColumn SortColumn { get; set; }
    bool SortDescending { get; set; }

    string CurrentTargetName { get; }
    string LastErrorKey { get; }
    IReadOnlyList<string> TellWarnings { get; }

    bool OpenCasino();
    void RequestCloseCasino();
    void ConfirmCloseCasino();
    void CancelCloseCasino();

    void SetPublicBroadcastChannel(GameChatChannel channel);
    void ToggleListeningChannel(GameChatChannel channel);

    CasinoTableInstance? AddTable(GameDefinition? game = null);
    void RemoveTable(Guid tableId);
    void SelectTable(Guid? tableId);
    void UpdateTableGame(Guid tableId, GameDefinition game);
    void UpdateTableAlias(Guid tableId, string alias);
    void StartTable(Guid tableId);
    void PauseOrResumeTable(Guid tableId);
    void StopTable(Guid tableId);
    void AdvanceTableStage(Guid tableId);
    void SetTableVariable(Guid tableId, string key, object value);

    void AssignTargetToSelectedTable();
    void UnseatPlayer(string playerName);
    string? GetPlayerActiveTableAlias(string playerName);
    IReadOnlyList<string> GetSeatedPlayers(Guid tableId);

    void SelectPlayer(string? playerName);
    void SettlePlayer(string playerName);
    void DismissError();
    void DismissTellWarnings();
    bool BroadcastAdvertisement();
}
