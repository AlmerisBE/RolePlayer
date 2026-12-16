namespace RolePlayer.Core.Emotes.Contracts;

public interface IPlayerStateProvider : IPlayerUnlockState {
    bool IsEmoteActive(uint emoteId);
    uint GetActiveEmoteId();
}