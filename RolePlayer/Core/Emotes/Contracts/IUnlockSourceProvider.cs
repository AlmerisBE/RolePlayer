namespace RolePlayer.Core.Emotes.Contracts;

using System;

public interface IUnlockSourceProvider {
    event Action? SourcesUpdated;
    string GetUnlockSource(uint emoteId);
}