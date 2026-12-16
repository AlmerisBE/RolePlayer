namespace RolePlayer.Tests.Core.Macros.Engine.Services;

using NSubstitute;
using RolePlayer.API.Interop.Contracts;
using RolePlayer.Core.Macros.Engine.Contracts;
using RolePlayer.Core.Macros.Engine.Instructions;
using RolePlayer.Core.Macros.Engine.Parsers;
using RolePlayer.Core.Macros.Engine.Services;
using RolePlayer.Core.Macros.Models;
using System.Collections.Generic;
using Xunit;

public class MacroCompilerTests {
    private MacroCompiler CreateCompiler() {
        var nativeExec = Substitute.For<INativeExecutionService>();
        var parsers = new List<IInstructionParser> {
            new WaitParser(),
            new LabelParser(),
            new GotoParser(),
            new SetVariableParser(),
            new CallMacroParser(),
            new StopParser()
        };

        return new MacroCompiler(parsers, nativeExec);
    }

    [Fact]
    public void TryCompile_WithInlineWaitTag_SplitsIntoCommandAndWaitInstructions() {
        var compiler = this.CreateCompiler();
        var macro = new RoleplayMacro { Content = "/wave <WAIT. 2.5 >" };

        bool result = compiler.TryCompile(macro, out var frame, out string error);

        Assert.True(result);
        Assert.Equal(string.Empty, error);
        Assert.NotNull(frame);
        Assert.Equal(2, frame!.Instructions.Count);
        Assert.IsType<NativeCommandInstruction>(frame.Instructions[0]);
        Assert.IsType<WaitInstruction>(frame.Instructions[1]);
    }

    [Fact]
    public void TryCompile_WithStandaloneWaitTag_CreatesSingleWaitInstruction() {
        var compiler = this.CreateCompiler();
        var macro = new RoleplayMacro { Content = "<wait.1>" };

        bool result = compiler.TryCompile(macro, out var frame, out _);

        Assert.True(result);
        Assert.NotNull(frame);
        Assert.Single(frame!.Instructions);
        Assert.IsType<WaitInstruction>(frame.Instructions[0]);
    }

    [Fact]
    public void TryCompile_WithDuplicateLabels_ReturnsFalseWithLineError() {
        var compiler = this.CreateCompiler();
        var macro = new RoleplayMacro { Content = "# label Start\n/sit\n# label start" };

        bool result = compiler.TryCompile(macro, out var frame, out string error);

        Assert.False(result);
        Assert.Null(frame);
        Assert.Contains("Duplicate label", error);
    }
}