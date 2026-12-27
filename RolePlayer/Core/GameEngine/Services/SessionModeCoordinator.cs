namespace RolePlayer.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Contracts;
using System;

public class SessionModeCoordinator : ISessionModeCoordinator {
    private readonly object syncLock = new();

    public bool IsSoloActive { get; private set; }
    public bool IsCasinoActive { get; private set; }

    public event Action? ModeChanged;

    public bool TryAcquireSolo() {
        lock (this.syncLock) {
            if (this.IsCasinoActive) return false;
            if (this.IsSoloActive) return true;
            this.IsSoloActive = true;
        }
        this.ModeChanged?.Invoke();
        return true;
    }

    public void ReleaseSolo() {
        bool changed = false;
        lock (this.syncLock) {
            if (this.IsSoloActive) {
                this.IsSoloActive = false;
                changed = true;
            }
        }
        if (changed) this.ModeChanged?.Invoke();
    }

    public bool TryAcquireCasino() {
        lock (this.syncLock) {
            if (this.IsSoloActive) return false;
            if (this.IsCasinoActive) return true;
            this.IsCasinoActive = true;
        }
        this.ModeChanged?.Invoke();
        return true;
    }

    public void ReleaseCasino() {
        bool changed = false;
        lock (this.syncLock) {
            if (this.IsCasinoActive) {
                this.IsCasinoActive = false;
                changed = true;
            }
        }
        if (changed) this.ModeChanged?.Invoke();
    }
}
