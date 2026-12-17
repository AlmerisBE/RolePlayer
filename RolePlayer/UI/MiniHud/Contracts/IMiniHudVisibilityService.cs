namespace RolePlayer.UI.MiniHud.Contracts;

using RolePlayer.Core.Configuration.Models;

public interface IMiniHudVisibilityService {
    bool ShouldHide(MiniHudConfig config);
}