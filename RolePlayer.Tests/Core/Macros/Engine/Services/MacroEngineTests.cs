namespace RolePlayer.Tests.Core.Macros.Engine.Services;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.API.Interop.Contracts;
using RolePlayer.Core.Logging.Contracts;
using RolePlayer.Core.Macros.Contracts;
using RolePlayer.Core.Macros.Engine.Contracts;
using RolePlayer.Core.Macros.Engine.Parsers;
using RolePlayer.Core.Macros.Engine.Services;
using RolePlayer.Core.Macros.Models;
using System.Collections.Generic;
using Xunit;

public class MacroEngineTests {
    private MacroEngine CreateEngine(
        out IMacroManagementService macroService,
        out ISystemVariableProvider sysVars,
        out INativeExecutionService nativeExec,
        out IFramework framework,
        out ILoggerService logger) {

        nativeExec = Substitute.For<INativeExecutionService>();
        var parsers = new List<IInstructionParser> {
            new WaitParser(),
            new LabelParser(),
            new GotoParser(),
            new SetVariableParser(),
            new CallMacroParser(),
            new StopParser()
        };

        var compiler = new MacroCompiler(parsers, nativeExec);
        macroService = Substitute.For<IMacroManagementService>();
        sysVars = Substitute.For<ISystemVariableProvider>();
        framework = Substitute.For<IFramework>();
        var objectTable = Substitute.For<IObjectTable>();
        logger = Substitute.For<ILoggerService>();

        return new MacroEngine(compiler, macroService, sysVars, framework, objectTable, logger);
    }

    [Fact]
    public void Play_RehydratesSystemVariablesAcrossFrames() {
        using var engine = this.CreateEngine(out _, out var sysVars, out var nativeExec, out var framework, out _);

        string currentTarget = "TargetA";
        sysVars.When(s => s.HydrateContext(Arg.Any<RolePlayer.Core.Macros.Engine.Models.MacroExecutionContext>()))
            .Do(ci => ci.Arg<RolePlayer.Core.Macros.Engine.Models.MacroExecutionContext>().Variables["Target.Name"] = currentTarget);

        var macro = new RoleplayMacro {
            Content = "/wave {Target.Name}\n/bow {Target.Name}"
        };

        engine.Play(macro);

        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        nativeExec.Received(1).Execute("/wave TargetA");

        currentTarget = "TargetB";
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        nativeExec.Received(1).Execute("/bow TargetB");
        Assert.False(engine.IsRunning);
    }

    [Fact]
    public void Play_WithInfiniteSubMacroRecursion_AbortsAtMaxCallDepth() {
        using var engine = this.CreateEngine(out var macroService, out _, out _, out var framework, out var logger);

        var recursiveMacro = new RoleplayMacro { CommandId = 1, Name = "Loop", Content = "# call 1" };
        macroService.GetMacroByCommandId(1).Returns(recursiveMacro);

        engine.Play(recursiveMacro);

        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);

        Assert.False(engine.IsRunning);
        logger.Received().Error(Arg.Is<string>(msg => msg.Contains("Maximum macro call depth")));
    }
}