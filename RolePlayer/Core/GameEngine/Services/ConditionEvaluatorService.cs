namespace RolePlayer.Core.GameEngine.Services;

using RolePlayer.Core.Expressions.Contracts;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Globalization;

public class ConditionEvaluatorService : IConditionEvaluatorService {
    private IExpressionEvaluator evaluator;

    public ConditionEvaluatorService(IExpressionEvaluator evaluator) {
        this.evaluator = evaluator;
    }

    public bool EvaluateAll(IEnumerable<string> expressions, GameSessionContext context) {
        if (expressions == null) return true;

        foreach (var expr in expressions) {
            if (!this.Evaluate(expr, context)) return false;
        }

        return true;
    }

    public bool Evaluate(string expression, GameSessionContext context) {
        return this.evaluator.Evaluate(expression, varName => {
            string resolvedVarName = InterpolateNestedTokens(varName, context);

            if (resolvedVarName.Equals("Participants.Count", StringComparison.OrdinalIgnoreCase)) return context.Participants.Count;
            if (resolvedVarName.Equals("Participants", StringComparison.OrdinalIgnoreCase)) return context.Participants;

            if (resolvedVarName.Equals("Bets.Count", StringComparison.OrdinalIgnoreCase)) return context.ActiveBets.Count;
            if (resolvedVarName.Equals("Bets.Pool", StringComparison.OrdinalIgnoreCase)) return context.TotalPoolAmount;
            if (resolvedVarName.Equals("Bets.PlayersCount", StringComparison.OrdinalIgnoreCase)) return CountDistinctBetPlayers(context.ActiveBets);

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

    private static int CountDistinctBetPlayers(List<PlayerBet> bets) {
        int count = bets.Count;
        if (count <= 1) return count;

        int distinct = 0;
        for (int i = 0; i < count; i++) {
            string candidate = bets[i].PlayerName;
            bool seenBefore = false;
            for (int j = 0; j < i; j++) {
                if (bets[j].PlayerName.Equals(candidate, StringComparison.OrdinalIgnoreCase)) {
                    seenBefore = true;
                    break;
                }
            }
            if (!seenBefore) distinct++;
        }

        return distinct;
    }

    private static string InterpolateNestedTokens(string rawName, GameSessionContext context) {
        if (string.IsNullOrEmpty(rawName) || !rawName.Contains('{')) return rawName;

        string resolved = rawName;

        if (context.CurrentEvent != null && resolved.Contains("{Event.", StringComparison.OrdinalIgnoreCase)) {
            resolved = resolved.Replace("{Event.Sender}", context.CurrentEvent.Sender, StringComparison.OrdinalIgnoreCase);

            if (context.CurrentEvent is ChatGameEvent chat) {
                resolved = resolved.Replace("{Event.Command}", chat.Command, StringComparison.OrdinalIgnoreCase);
                resolved = resolved.Replace("{Event.Arg1}", chat.GetArgument(1), StringComparison.OrdinalIgnoreCase);
                resolved = resolved.Replace("{Event.Arg2}", chat.GetArgument(2), StringComparison.OrdinalIgnoreCase);
                resolved = resolved.Replace("{Event.Arg3}", chat.GetArgument(3), StringComparison.OrdinalIgnoreCase);
            }
            else if (context.CurrentEvent is DiceRollGameEvent dice) {
                resolved = resolved.Replace("{Event.Roll}", dice.Roll.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
                resolved = resolved.Replace("{Event.MaxRoll}", dice.MaxRoll.ToString(CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase);
            }
        }

        if (resolved.Contains("{Var.", StringComparison.OrdinalIgnoreCase)) {
            foreach (var kvp in context.Variables) {
                if (kvp.Key.StartsWith("__", StringComparison.Ordinal)) continue;
                if (kvp.Value is not (string or ValueType)) continue;
                resolved = resolved.Replace($"{{Var.{kvp.Key}}}", kvp.Value.ToString() ?? string.Empty, StringComparison.OrdinalIgnoreCase);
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
                "ishost" => chat.IsLocalPlayer,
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