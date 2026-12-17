namespace RolePlayer.Core.Emotes.Contracts;

using RolePlayer.Core.Emotes.Models;

public interface IEmoteFallbackProvider {
    EnrichedEmote? ResolveEmote(uint emoteId);
}