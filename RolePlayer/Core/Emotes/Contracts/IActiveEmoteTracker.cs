namespace RolePlayer.Core.Emotes.Contracts;

using RolePlayer.Core.Emotes.Models;
using System;

public interface IActiveEmoteTracker {
    event Action<ActiveEmoteSnapshot?>? ActiveEmoteChanged;
    ActiveEmoteSnapshot? CurrentEmote { get; }
}