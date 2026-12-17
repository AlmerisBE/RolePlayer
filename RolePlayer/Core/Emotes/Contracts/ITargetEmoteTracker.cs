namespace RolePlayer.Core.Emotes.Contracts;

using RolePlayer.Core.Emotes.Models;
using System;

public interface ITargetEmoteTracker {
    event Action<TargetEmoteSnapshot?>? TargetEmoteChanged;
    TargetEmoteSnapshot? CurrentTarget { get; }
}