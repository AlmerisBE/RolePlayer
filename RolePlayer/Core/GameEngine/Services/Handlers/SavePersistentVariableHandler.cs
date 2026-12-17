namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Globalization;

public class SavePersistentVariableHandler : IGameActionHandler {
    private IGamePersistentStateService persistentState;

    public string ActionType => "SavePersistentVariable";

    public SavePersistentVariableHandler(IGamePersistentStateService persistentState) {
        this.persistentState = persistentState;
    }

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        if (!action.Parameters.TryGetValue("Key", out var rawKey) || string.IsNullOrWhiteSpace(rawKey)) return;

        string key = executionService.FormatString(rawKey, context);
        string sourceVar = action.Parameters.TryGetValue("SourceVar", out var sv) && !string.IsNullOrWhiteSpace(sv)
            ? executionService.FormatString(sv, context)
            : key;

        if (!context.Variables.TryGetValue(sourceVar, out var rawVal) || rawVal == null) return;

        string serialized = Convert.ToString(rawVal, CultureInfo.InvariantCulture) ?? string.Empty;
        this.persistentState.SetValue(key, serialized);
    }
}