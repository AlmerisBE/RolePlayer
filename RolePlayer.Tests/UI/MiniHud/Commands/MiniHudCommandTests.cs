namespace RolePlayer.Tests.UI.MiniHud.Commands;

using NSubstitute;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.UI.MiniHud.Commands;
using RolePlayer.UI.MiniHud.Contracts;
using Xunit;

public class MiniHudCommandTests {
    [Fact]
    public void Execute_DispatchesVisibilityLockAndIdleSubcommands() {
        var presenter = Substitute.For<IMiniHudPresenter>();
        var hudConfig = new MiniHudConfig { HideWhenIdle = false };
        presenter.Config.Returns(hudConfig);

        var command = new MiniHudCommand(presenter);

        command.Execute(string.Empty);
        presenter.Received(1).ToggleVisibility();

        command.Execute("lock");
        presenter.Received(1).ToggleLock();

        command.Execute("idle");
        presenter.Received(1).SetHideWhenIdle(true);
    }
}