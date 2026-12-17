namespace RolePlayer.Tests.UI.MiniHud.Commands;

using NSubstitute;
using RolePlayer.Core.DeathRoll.Contracts;
using RolePlayer.UI.MiniHud.Commands;
using Xunit;

public class DeathRollCommandTests {
    [Fact]
    public void Execute_RoutesRollNextNewCustomMaxAndResetArguments() {
        var service = Substitute.For<IDeathRollService>();
        var command = new DeathRollCommand(service);

        command.Execute(string.Empty);
        service.Received(1).RollNext();

        command.Execute("new");
        service.Received(1).StartNewRoll(null);

        command.Execute("500");
        service.Received(1).StartNewRoll(500);

        command.Execute("reset");
        service.Received(1).Reset();
    }
}