namespace RolePlayer.Tests;

using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using RolePlayer.Core.DeathRoll.Contracts;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Framework;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.Macros.Engine.Contracts;
using RolePlayer.Core.Statistics.Contracts;
using RolePlayer.UI.MiniHud.Contracts;
using RolePlayer.UI.Statistics.Contracts;
using System.IO;
using Xunit;

public class RolePlayerPluginTests {
    [Fact]
    public void Plugin_OnInitializationAndDisposal_BuildsAndDisposesContainerWithoutErrors() {
        var services = new ServiceCollection();

        var mockPluginInterface = Substitute.For<IDalamudPluginInterface>();
        var tempConfigPath = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        mockPluginInterface.ConfigDirectory.Returns(new DirectoryInfo(tempConfigPath));

        services.AddSingleton(mockPluginInterface);
        services.AddSingleton(Substitute.For<IChatGui>());
        services.AddSingleton(Substitute.For<ICommandManager>());
        services.AddSingleton(Substitute.For<IClientState>());
        services.AddSingleton(Substitute.For<IPluginLog>());
        services.AddSingleton(Substitute.For<IDataManager>());
        services.AddSingleton(Substitute.For<IObjectTable>());
        services.AddSingleton(Substitute.For<IGameInteropProvider>());
        services.AddSingleton(Substitute.For<ITextureProvider>());
        services.AddSingleton(Substitute.For<IFramework>());
        services.AddSingleton(Substitute.For<ICondition>());
        services.AddSingleton(Substitute.For<IKeyState>());
        services.AddSingleton(Substitute.For<ISigScanner>());
        services.AddSingleton(Substitute.For<ITargetManager>());

        services.AddPluginFeatures();

        try {
            var serviceProvider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true });

            Assert.NotNull(serviceProvider.GetRequiredService<IPlayerStateProvider>());
            Assert.NotNull(serviceProvider.GetRequiredService<IEmoteCache>());
            Assert.NotNull(serviceProvider.GetRequiredService<IMacroEngine>());
            Assert.NotNull(serviceProvider.GetRequiredService<IGameSessionService>());
            Assert.NotNull(serviceProvider.GetRequiredService<IActiveEmoteTracker>());
            Assert.NotNull(serviceProvider.GetRequiredService<IMiniHudPresenter>());
            Assert.NotNull(serviceProvider.GetRequiredService<ITargetEmoteTracker>());
            Assert.NotNull(serviceProvider.GetRequiredService<IEmoteStatisticsService>());
            Assert.NotNull(serviceProvider.GetRequiredService<IStatisticsPresenter>());
            Assert.NotNull(serviceProvider.GetRequiredService<IDeathRollService>());
            Assert.NotNull(serviceProvider.GetRequiredService<IIdleEmoteClassifier>());

            var disposeException = Record.Exception(() => serviceProvider.Dispose());
            Assert.Null(disposeException);
        }
        finally {
            if (Directory.Exists(tempConfigPath)) Directory.Delete(tempConfigPath, true);
        }
    }
}