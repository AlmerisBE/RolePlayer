namespace RolePlayer.Core.GameEngine.Contracts;

using RolePlayer.Core.GameEngine.Models;
using System;

public interface IChatBroadcaster {
    bool FallbackToPublicOnTellFailure { get; set; }
    event Action<string, string>? TellDeliveryFailed;

    void Broadcast(string message, GameChatChannel channel);
    void SendTell(string targetPlayer, string message, GameChatChannel? fallbackChannel = null);
    void ClearQueue();
}