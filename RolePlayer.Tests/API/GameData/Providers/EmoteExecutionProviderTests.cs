namespace RolePlayer.Tests.API.GameData.Providers;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.API.GameData.Providers;
using RolePlayer.API.Interop.Contracts;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Logging.Contracts;
using Xunit;

public class EmoteExecutionProviderTests {
    [Fact]
    public void CyclePose_ExecutesNativeCposeCommand() {
        var dataManager = Substitute.For<IDataManager>();
        var playerState = Substitute.For<IPlayerStateProvider>();
        var logger = Substitute.For<ILoggerService>();
        var nativeExec = Substitute.For<INativeExecutionService>();

        var provider = new EmoteExecutionProvider(dataManager, playerState, logger, nativeExec);

        provider.CyclePose();

        nativeExec.Received(1).Execute("/cpose");
    }
}