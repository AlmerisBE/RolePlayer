namespace RolePlayer.Core.Macros.Engine.Models;

using System;
using System.Collections.Generic;
using System.Numerics;

public class MacroExecutionContext {
    public const int MaxCallDepth = 16;

    public Guid RootMacroId { get; set; }
    public Stack<MacroCallFrame> CallStack { get; } = new();
    public Dictionary<string, object> Variables { get; } = new(StringComparer.OrdinalIgnoreCase);
    public MacroExecutionState State { get; set; } = MacroExecutionState.Running;

    public DateTime ResumeTime { get; set; } = DateTime.MinValue;
    public bool CancelOnMove { get; set; }
    public Vector3 LastKnownPosition { get; set; }
    public DateTime LastMovementTime { get; set; } = DateTime.UtcNow;

    public bool? LastConditionResult { get; set; }
    public bool YieldFrame { get; set; }
    public string LastErrorMessage { get; set; } = string.Empty;

    public Func<DateTime> UtcNowProvider { get; init; } = static () => DateTime.UtcNow;
    public Func<int, (MacroCallFrame? Frame, bool Found, string Error)>? SubMacroResolver { get; init; }
}