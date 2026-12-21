namespace RolePlayer.Tests.Core.GameEngine;

using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using RolePlayer.API.Interop.Contracts;
using RolePlayer.Core.Expressions.Contracts;
using RolePlayer.Core.GameEngine;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Engines;
using RolePlayer.Core.Logging.Contracts;
using System.IO;
using System.Linq;
using Xunit;

public class GameEngineFeatureTests {
    [Fact]
    public void RegisterServices_ResolvesStatelessActionHandlersAsSingletonsAndExecutionBusesAsTransients() {
        var services = new ServiceCollection();

        var pluginInterface = Substitute.For<IDalamudPluginInterface>();
        pluginInterface.ConfigDirectory.Returns(new DirectoryInfo(Path.GetTempPath()));

        services.AddSingleton(pluginInterface);
        services.AddSingleton(Substitute.For<ILoggerService>());
        services.AddSingleton(Substitute.For<IFramework>());
        services.AddSingleton(Substitute.For<IChatGui>());
        services.AddSingleton(Substitute.For<IObjectTable>());
        services.AddSingleton(Substitute.For<IClientState>());
        services.AddSingleton(Substitute.For<ICondition>());
        services.AddSingleton(Substitute.For<INativeExecutionService>());
        services.AddSingleton(Substitute.For<IExpressionEvaluator>());

        new GameEngineFeature().RegisterServices(services);

        using var provider = services.BuildServiceProvider();

        var handlersFirst = provider.GetServices<IGameActionHandler>().ToList();
        var handlersSecond = provider.GetServices<IGameActionHandler>().ToList();

        Assert.Equal(29, handlersFirst.Count);
        for (int i = 0; i < handlersFirst.Count; i++)
            Assert.Same(handlersFirst[i], handlersSecond[i]);

        // Execution services and engines must remain isolated per session
        var execA = provider.GetRequiredService<IGameActionExecutionService>();
        var execB = provider.GetRequiredService<IGameActionExecutionService>();
        Assert.NotSame(execA, execB);

        using var engineA = provider.GetRequiredService<StateMachineEngine>();
        using var engineB = provider.GetRequiredService<StateMachineEngine>();
        Assert.NotSame(engineA, engineB);
    }
}