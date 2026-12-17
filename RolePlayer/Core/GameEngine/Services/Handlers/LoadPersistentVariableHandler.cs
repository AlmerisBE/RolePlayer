namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System.Globalization;

public class LoadPersistentVariableHandler : IGameActionHandler {
    private IGamePersistentStateService persistentState;

    public string ActionType => "LoadPersistentVariable";

    public LoadPersistentVariableHandler(IGamePersistentStateService persistentState) {
        this.persistentState = persistentState;
    }

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        if (!action.Parameters.TryGetValue("Key", out var rawKey) || string.IsNullOrWhiteSpace(rawKey)) return;

        string key = executionService.FormatString(rawKey, context);
        string targetVar = action.Parameters.TryGetValue("TargetVar", out var tv) && !string.IsNullOrWhiteSpace(tv)
            ? executionService.FormatString(tv, context)
            : key;

        string defaultVal = action.Parameters.TryGetValue("DefaultValue", out var dv)
            ? executionService.FormatString(dv, context)
            : "0";

        string effectiveRaw = this.persistentState.TryGetValue(key, out string stored) ? stored : defaultVal;

        if (long.TryParse(effectiveRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long longVal))
            context.Variables[targetVar] = longVal;
        else
            context.Variables[targetVar] = effectiveRaw;
    }
}