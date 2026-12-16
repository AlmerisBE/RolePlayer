namespace RolePlayer.Core.Macros.Engine.Instructions;

using RolePlayer.Core.Macros.Engine.Contracts;
using RolePlayer.Core.Macros.Engine.Models;

public class CallMacroInstruction : IMacroInstruction {
    private int commandId;

    public CallMacroInstruction(int commandId) {
        this.commandId = commandId;
    }

    public void Execute(MacroExecutionContext context) {
        if (context.CallStack.Count >= MacroExecutionContext.MaxCallDepth) {
            context.LastErrorMessage = $"Maximum macro call depth ({MacroExecutionContext.MaxCallDepth}) exceeded.";
            context.State = MacroExecutionState.Error;
            return;
        }

        if (context.SubMacroResolver == null) {
            context.LastErrorMessage = "Sub-macro resolver is not configured.";
            context.State = MacroExecutionState.Error;
            return;
        }

        var resolved = context.SubMacroResolver(this.commandId);
        if (!resolved.Found) return;

        if (resolved.Frame != null) {
            context.CallStack.Push(resolved.Frame);
        }
        else {
            context.LastErrorMessage = resolved.Error;
            context.State = MacroExecutionState.Error;
        }
    }
}