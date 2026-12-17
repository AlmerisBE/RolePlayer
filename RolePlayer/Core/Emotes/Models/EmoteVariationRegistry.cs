namespace RolePlayer.Core.Emotes.Models;

using System.Collections.Generic;

public static class EmoteVariationRegistry {
    private static readonly HashSet<uint> VariationIds = new() { 50, 52, 53, 174 };

    public static bool HasVariations(uint emoteId) => VariationIds.Contains(emoteId);
}