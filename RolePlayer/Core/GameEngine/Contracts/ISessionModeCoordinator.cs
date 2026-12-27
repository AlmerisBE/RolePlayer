namespace RolePlayer.Core.GameEngine.Contracts;

using System;

public interface ISessionModeCoordinator {
    bool IsSoloActive { get; }
    bool IsCasinoActive { get; }

    event Action? ModeChanged;

    bool TryAcquireSolo();
    void ReleaseSolo();
    bool TryAcquireCasino();
    void ReleaseCasino();
}
