namespace RolePlayer.Core.GameEngine.Services;

using RolePlayer.Core.Expressions.Contracts;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Linq;

public class ConditionEvaluatorService : IConditionEvaluatorService {
    private IExpressionEvaluator evaluator;

    public ConditionEvaluatorService(IExpressionEvaluator evaluator) {
        this.evaluator = evaluator;
    }

    public bool EvaluateAll(IEnumerable<string> expressions, GameSessionContext context) {
        if (expressions == null) return true;

        foreach (var expr in expressions)
            if (!this.Evaluate(expr, context)) return false;

        return true;
    }

    public bool Evaluate(string expression, GameSessionContext context) {
        string preparedExpression = InterpolateNestedTokens(expression, context);

        return this.evaluator.Evaluate(preparedExpression, varName => {
            string resolvedVarName = InterpolateNestedTokens(varName, context);

            if (resolvedVarName.Equals("Participants.Count", StringComparison.OrdinalIgnoreCase)) return context.Participants.Count;
            if (resolvedVarName.Equals("Participants", StringComparison.OrdinalIgnoreCase)) return context.Participants;

            if (resolvedVarName.Equals("Bets.Count", StringComparison.OrdinalIgnoreCase)) return context.ActiveBets.Count;
            if (resolvedVarName.Equals("Bets.Pool", StringComparison.OrdinalIgnoreCase)) return context.TotalPoolAmount;
            if (resolvedVarName.Equals("Bets.PlayersCount", StringComparison.OrdinalIgnoreCase))
                return context.ActiveBets.Select(b => b.PlayerName).Distinct(StringComparer.OrdinalIgnoreCase).Count();

            if (resolvedVarName.StartsWith("Var.", StringComparison.OrdinalIgnoreCase)) {
                string v = resolvedVarName.Substring(4);
                return context.Variables.TryGetValue(v, out var val) ? val : null;
            }

            if (resolvedVarName.StartsWith("Event.", StringComparison.OrdinalIgnoreCase))
                return ResolveEventProperty(resolvedVarName.Substring(6), context.CurrentEvent);

            if (context.Variables.TryGetValue(resolvedVarName, out var directVal)) return directVal;

            return null;
        });
    }

    private static string InterpolateNestedTokens(string rawName, GameSessionContext context) {
        string resolved = rawName;

        if (context.CurrentEvent != null) {
            resolved = resolved.Replace("{Event.Sender}", context.CurrentEvent.Sender, StringComparison.OrdinalIgnoreCase);

            if (context.CurrentEvent is ChatGameEvent chat) {
                resolved = resolved.Replace("{Event.Command}", chat.Command, StringComparison.OrdinalIgnoreCase);
                resolved = resolved.Replace("{Event.Arg1}", chat.GetArgument(1), StringComparison.OrdinalIgnoreCase);
                resolved = resolved.Replace("{Event.Arg2}", chat.GetArgument(2), StringComparison.OrdinalIgnoreCase);
                resolved = resolved.Replace("{Event.Arg3}", chat.GetArgument(3), StringComparison.OrdinalIgnoreCase);
            }
            else if (context.CurrentEvent is DiceRollGameEvent dice) {
                resolved = resolved.Replace("{Event.Roll}", dice.Roll.ToString(), StringComparison.OrdinalIgnoreCase);
                resolved = resolved.Replace("{Event.MaxRoll}", dice.MaxRoll.ToString(), StringComparison.OrdinalIgnoreCase);
            }
        }

        if (resolved.Contains("{Var.", StringComparison.OrdinalIgnoreCase)) {
            foreach (var kvp in context.Variables) {
                if (kvp.Value is List<string>) continue;
                resolved = resolved.Replace($"{{Var.{kvp.Key}}}", kvp.Value?.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
            }
        }

        return resolved;
    }

    private static object? ResolveEventProperty(string propName, GameEvent? currentEvent) {
        if (currentEvent == null) return null;

        string prop = propName.ToLowerInvariant();
        if (prop == "sender") return currentEvent.Sender;

        if (currentEvent is ChatGameEvent chat) {
            return prop switch {
                "message" => chat.Message,
                "command" => chat.Command,
                "args" => chat.RawArguments,
                "argcount" => chat.Arguments.Count,
                "arg1" => chat.GetArgument(1),
                "arg2" => chat.GetArgument(2),
                "arg3" => chat.GetArgument(3),
                _ => null
            };
        }

        if (currentEvent is DiceRollGameEvent dice) {
            return prop switch {
                "roll" => dice.Roll,
                "maxroll" => dice.MaxRoll,
                "ishost" => dice.IsLocalPlayer,
                _ => null
            };
        }

        if (currentEvent is EmoteGameEvent emote && prop == "emoteid")
            return emote.EmoteId;

        return null;
    }
}