namespace RolePlayer.Core.Macros.Engine.Services;

using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.Logging.Contracts;
using RolePlayer.Core.Macros.Contracts;
using RolePlayer.Core.Macros.Engine.Contracts;
using RolePlayer.Core.Macros.Engine.Models;
using RolePlayer.Core.Macros.Models;
using System;
using System.Numerics;

public class MacroEngine : IMacroEngine, IDisposable {
    public const int MaxCallStackDepth = 16;

    private IMacroCompiler compiler;
    private IMacroManagementService macroManagementService;
    private ISystemVariableProvider systemVariableProvider;
    private IFramework framework;
    private IObjectTable objectTable;
    private ILoggerService logger;
    private Func<DateTime> utcNowProvider;

    private MacroExecutionContext? currentContext;
    private bool hadLocalPlayerAtStart = false;

    public bool IsRunning => this.currentContext != null && this.currentContext.State != MacroExecutionState.Finished && this.currentContext.State != MacroExecutionState.Error;
    public Guid? ExecutingMacroId => this.currentContext?.RootMacroId;

    [ActivatorUtilitiesConstructor]
    public MacroEngine(
        IMacroCompiler compiler,
        IMacroManagementService macroManagementService,
        ISystemVariableProvider systemVariableProvider,
        IFramework framework,
        IObjectTable objectTable,
        ILoggerService logger)
        : this(compiler, macroManagementService, systemVariableProvider, framework, objectTable, logger, null) { }

    public MacroEngine(
        IMacroCompiler compiler,
        IMacroManagementService macroManagementService,
        ISystemVariableProvider systemVariableProvider,
        IFramework framework,
        IObjectTable objectTable,
        ILoggerService logger,
        Func<DateTime>? utcNowProvider) {

        this.compiler = compiler;
        this.macroManagementService = macroManagementService;
        this.systemVariableProvider = systemVariableProvider;
        this.framework = framework;
        this.objectTable = objectTable;
        this.logger = logger;
        this.utcNowProvider = utcNowProvider ?? (() => DateTime.UtcNow);
    }

    public void Play(RoleplayMacro macro) {
        if (this.IsRunning) {
            this.logger.Warning("A macro is already running. Ignoring new request.");
            return;
        }

        if (!this.compiler.TryCompile(macro, out var frame, out string error) || frame == null) {
            this.logger.Error($"Failed to compile macro '{macro.Name}': {error}");
            return;
        }

        this.currentContext = new MacroExecutionContext {
            RootMacroId = macro.Id,
            CancelOnMove = true,
            LastMovementTime = this.utcNowProvider(),
            UtcNowProvider = this.utcNowProvider,
            SubMacroResolver = this.ResolveSubMacro
        };

        var player = this.objectTable.LocalPlayer;
        this.hadLocalPlayerAtStart = player != null && player.Address != nint.Zero;
        if (player != null) this.currentContext.LastKnownPosition = player.Position;

        this.systemVariableProvider.HydrateContext(this.currentContext);

        this.currentContext.CallStack.Push(frame);
        this.framework.Update += this.OnFrameworkUpdate;
    }

    private (MacroCallFrame? Frame, bool Found, string Error) ResolveSubMacro(int commandId) {
        bool exceedsMaxDepth = this.currentContext != null && this.currentContext.CallStack.Count >= MaxCallStackDepth;
        if (exceedsMaxDepth) return (null, true, $"Maximum sub-macro recursion depth ({MaxCallStackDepth}) exceeded (Command ID {commandId}).");

        var subMacro = this.macroManagementService.GetMacroByCommandId(commandId);
        if (subMacro == null) {
            this.logger.Warning($"Sub-macro with Command ID {commandId} was not found.");
            return (null, false, string.Empty);
        }

        bool compiled = this.compiler.TryCompile(subMacro, out var frame, out string error) && frame != null;
        if (compiled) return (frame, true, string.Empty);

        return (null, true, $"Failed to compile sub-macro '{subMacro.Name}' (ID {commandId}): {error}");
    }

    public void Stop() {
        if (this.currentContext != null) this.currentContext.State = MacroExecutionState.Finished;
        this.framework.Update -= this.OnFrameworkUpdate;
        this.currentContext = null;
        this.hadLocalPlayerAtStart = false;
    }

    private void OnFrameworkUpdate(IFramework fw) {
        if (this.currentContext == null || this.currentContext.State == MacroExecutionState.Finished || this.currentContext.State == MacroExecutionState.Error) {
            this.Stop();
            return;
        }

        if (this.hadLocalPlayerAtStart) {
            var livePlayer = this.objectTable.LocalPlayer;
            if (livePlayer == null || livePlayer.Address == nint.Zero) {
                this.logger.Warning("[MacroEngine] Local player became unavailable. Stopping running macro.");
                this.Stop();
                return;
            }
        }

        this.HandleMovementSuspension();

        if (this.currentContext.State == MacroExecutionState.Suspended) return;
        if (this.utcNowProvider() < this.currentContext.ResumeTime) return;

        // Refresh live system variables (target, distance, job) before executing instructions
        this.systemVariableProvider.HydrateContext(this.currentContext);

        int executionLimit = 10;
        int executed = 0;

        while (this.currentContext.State == MacroExecutionState.Running && this.utcNowProvider() >= this.currentContext.ResumeTime && executed < executionLimit) {
            if (this.currentContext.CallStack.Count == 0) {
                this.currentContext.State = MacroExecutionState.Finished;
                break;
            }

            var currentFrame = this.currentContext.CallStack.Peek();
            if (currentFrame.ProgramCounter >= currentFrame.Instructions.Count) {
                this.currentContext.CallStack.Pop();
                continue;
            }

            var instruction = currentFrame.Instructions[currentFrame.ProgramCounter];
            currentFrame.ProgramCounter++;

            try {
                instruction.Execute(this.currentContext);
                bool hasErrorMsg = this.currentContext.State == MacroExecutionState.Error && !string.IsNullOrEmpty(this.currentContext.LastErrorMessage);
                if (hasErrorMsg) this.logger.Error($"[MacroEngine] {this.currentContext.LastErrorMessage}");
            }
            catch (Exception ex) {
                this.logger.Error(ex, "Error executing macro instruction.");
                this.currentContext.State = MacroExecutionState.Error;
            }

            executed++;

            if (this.currentContext.YieldFrame) {
                this.currentContext.YieldFrame = false;
                break;
            }
        }

        while (this.currentContext.CallStack.Count > 0 &&
               this.currentContext.CallStack.Peek().ProgramCounter >= this.currentContext.CallStack.Peek().Instructions.Count) {
            this.currentContext.CallStack.Pop();
        }

        bool isFinished = this.currentContext.CallStack.Count == 0 &&
                          this.currentContext.State == MacroExecutionState.Running &&
                          this.utcNowProvider() >= this.currentContext.ResumeTime;
        if (isFinished) this.currentContext.State = MacroExecutionState.Finished;

        if (this.currentContext.State == MacroExecutionState.Finished || this.currentContext.State == MacroExecutionState.Error) this.Stop();
    }

    private void HandleMovementSuspension() {
        if (!this.currentContext!.CancelOnMove) return;

        var player = this.objectTable.LocalPlayer;
        if (player == null) return;

        var currentPos = player.Position;
        float distance = Vector3.Distance(currentPos, this.currentContext.LastKnownPosition);

        if (distance > 0.05f) {
            if (this.currentContext.State == MacroExecutionState.Running) this.currentContext.State = MacroExecutionState.Suspended;

            this.currentContext.LastKnownPosition = currentPos;
            this.currentContext.LastMovementTime = this.utcNowProvider();
            return;
        }

        bool shouldResume = this.currentContext.State == MacroExecutionState.Suspended &&
                            (this.utcNowProvider() - this.currentContext.LastMovementTime).TotalSeconds > 0.5;
        if (shouldResume) this.currentContext.State = MacroExecutionState.Running;
    }

    public void Dispose() => this.Stop();
}