namespace RolePlayer.Tests.Core.Macros.Engine.Services;

using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Logging.Contracts;
using RolePlayer.Core.Macros.Contracts;
using RolePlayer.Core.Macros.Engine.Contracts;
using RolePlayer.Core.Macros.Engine.Models;
using RolePlayer.Core.Macros.Engine.Services;
using RolePlayer.Core.Macros.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

public class MacroEngineStabilityTests {
    private static MacroCallFrame CreateCallFrame(List<IMacroInstruction> instructions) {
        var frameType = typeof(MacroCallFrame);
        foreach (var ctor in frameType.GetConstructors()) {
            var parameters = ctor.GetParameters();
            var args = new object?[parameters.Length];
            bool matchedList = false;

            for (int i = 0; i < parameters.Length; i++) {
                var pType = parameters[i].ParameterType;
                if (pType.IsAssignableFrom(typeof(List<IMacroInstruction>))) {
                    args[i] = instructions;
                    matchedList = true;
                }
                else if (pType == typeof(string)) { args[i] = "TestMacro"; }
                else if (pType == typeof(Guid)) { args[i] = Guid.NewGuid(); }
                else { args[i] = pType.IsValueType ? Activator.CreateInstance(pType) : null; }
            }

            if (matchedList || parameters.Length == 0) {
                var instance = (MacroCallFrame)ctor.Invoke(args);
                if (!matchedList) {
                    var prop = frameType.GetProperties().FirstOrDefault(p => p.CanWrite && p.PropertyType.IsAssignableFrom(typeof(List<IMacroInstruction>)));
                    prop?.SetValue(instance, instructions);
                    if (prop == null && instance.Instructions is ICollection<IMacroInstruction> col)
                        foreach (var item in instructions) col.Add(item);
                }
                return instance;
            }
        }

        throw new InvalidOperationException("Unable to construct MacroCallFrame for test.");
    }

    [Fact]
    public void Play_WithCircularSubMacroRecursion_AbortsCleanlyAtMaxCallStackDepth() {
        var compiler = Substitute.For<IMacroCompiler>();
        var macroMgmt = Substitute.For<IMacroManagementService>();
        var sysVars = Substitute.For<ISystemVariableProvider>();
        var framework = Substitute.For<IFramework>();
        var objectTable = Substitute.For<IObjectTable>();
        var logger = Substitute.For<ILoggerService>();

        var recursiveMacro = new RoleplayMacro { Id = Guid.NewGuid(), Name = "RecursiveLoop" };
        macroMgmt.GetMacroByCommandId(1).Returns(recursiveMacro);

        var recursiveInstruction = Substitute.For<IMacroInstruction>();
        recursiveInstruction
            .When(x => x.Execute(Arg.Any<MacroExecutionContext>()))
            .Do(ci => {
                var ctx = ci.Arg<MacroExecutionContext>();
                var resolved = ctx.SubMacroResolver!(1);
                if (resolved.Frame != null) {
                    ctx.CallStack.Push(resolved.Frame);
                }
                else {
                    ctx.LastErrorMessage = resolved.Error;
                    ctx.State = MacroExecutionState.Error;
                }
            });

        compiler.TryCompile(recursiveMacro, out Arg.Any<MacroCallFrame?>(), out Arg.Any<string>())
            .Returns(ci => {
                ci[1] = CreateCallFrame(new List<IMacroInstruction> { recursiveInstruction });
                ci[2] = string.Empty;
                return true;
            });

        using var engine = new MacroEngine(compiler, macroMgmt, sysVars, framework, objectTable, logger);

        engine.Play(recursiveMacro);
        Assert.True(engine.IsRunning);

        for (int tick = 0; tick < 5 && engine.IsRunning; tick++)
            framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);

        Assert.False(engine.IsRunning);
        logger.Received().Error(Arg.Is<string>(s => s.Contains("recursion depth")));
    }

    [Fact]
    public void OnFrameworkUpdate_StopsRunningMacroWhenLocalPlayerDespawnsDuringZoneChange() {
        var compiler = Substitute.For<IMacroCompiler>();
        var macroMgmt = Substitute.For<IMacroManagementService>();
        var sysVars = Substitute.For<ISystemVariableProvider>();
        var framework = Substitute.For<IFramework>();
        var objectTable = Substitute.For<IObjectTable>();
        var logger = Substitute.For<ILoggerService>();

        var player = Substitute.For<IPlayerCharacter>();
        player.Address.Returns(0x4000);
        objectTable.LocalPlayer.Returns(player);

        int executionCount = 0;
        var yieldingInstruction = Substitute.For<IMacroInstruction>();
        yieldingInstruction
            .When(x => x.Execute(Arg.Any<MacroExecutionContext>()))
            .Do(ci => {
                executionCount++;
                ci.Arg<MacroExecutionContext>().YieldFrame = true;
            });

        var macro = new RoleplayMacro { Id = Guid.NewGuid(), Name = "ZoneSafeMacro" };
        compiler.TryCompile(macro, out Arg.Any<MacroCallFrame?>(), out Arg.Any<string>())
            .Returns(ci => {
                ci[1] = CreateCallFrame(new List<IMacroInstruction> { yieldingInstruction, yieldingInstruction });
                ci[2] = string.Empty;
                return true;
            });

        using var engine = new MacroEngine(compiler, macroMgmt, sysVars, framework, objectTable, logger);

        engine.Play(macro);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);
        Assert.Equal(1, executionCount);
        Assert.True(engine.IsRunning);

        // Simulate teleport / logout unloading LocalPlayer
        objectTable.LocalPlayer.Returns((IPlayerCharacter?)null);
        framework.Update += Raise.Event<IFramework.OnUpdateDelegate>(framework);

        Assert.False(engine.IsRunning);
        Assert.Equal(1, executionCount);
    }
}