namespace RolePlayer.Tests.API.GameData.Providers;

using NSubstitute;
using RolePlayer.API.GameData.Providers;
using RolePlayer.API.Interop.Contracts;
using Xunit;

public class DiceCommandExecutorTests {
    [Theory]
    [InlineData(542, "/random 542")]
    [InlineData(1, "/random 2")]
    [InlineData(5000, "/random 999")]
    public void ExecuteRandom_ClampsToValidGameBoundsAndExecutesCommand(int inputMax, string expectedCommand) {
        var nativeExec = Substitute.For<INativeExecutionService>();
        var executor = new DiceCommandExecutor(nativeExec);

        executor.ExecuteRandom(inputMax);

        nativeExec.Received(1).Execute(expectedCommand);
    }
}