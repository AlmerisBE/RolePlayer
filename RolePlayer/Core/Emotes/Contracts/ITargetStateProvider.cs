namespace RolePlayer.Core.Emotes.Contracts;

public readonly record struct RawTargetState(ulong TargetObjectId, uint ActiveEmoteId, bool IsPlayer);

public interface ITargetStateProvider {
    bool TryGetTargetState(out RawTargetState state);
    string ResolveCurrentTargetName();
}