namespace RolePlayer.Core.Expressions.Services;

using RolePlayer.Core.Expressions.Contracts;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public class ExpressionEvaluator : IExpressionEvaluator {
    private static readonly string[] KnownOperators = { "==", "!=", ">=", "<=", " CONTAINS ", " NOT_CONTAINS ", ">", "<", "=" };

    public bool Validate(string expression, out string errorMessage) {
        errorMessage = string.Empty;
        if (string.IsNullOrWhiteSpace(expression)) {
            errorMessage = "Condition expression is empty.";
            return false;
        }

        var orParts = SplitOutsideQuotes(expression, "||");
        if (orParts.Count > 1) {
            foreach (var part in orParts)
                if (!this.Validate(part, out errorMessage)) return false;
            return true;
        }

        var andParts = SplitOutsideQuotes(expression, "&&");
        if (andParts.Count > 1) {
            foreach (var part in andParts)
                if (!this.Validate(part, out errorMessage)) return false;
            return true;
        }

        bool hasOperator = KnownOperators.Any(op => expression.IndexOf(op, StringComparison.OrdinalIgnoreCase) != -1);

        if (!hasOperator) {
            string trimmed = expression.Trim();
            string core = trimmed.StartsWith("!") ? trimmed.Substring(1).Trim() : trimmed;

            if (core.StartsWith("{") && core.EndsWith("}")) return true;

            errorMessage = "Expression is missing an operator, or is not a valid boolean variable (e.g., {Emote.Unlocked./dance}).";
            return false;
        }

        if (!expression.Contains("{") || !expression.Contains("}")) {
            errorMessage = "Expression must contain at least one variable enclosed in curly braces { }.";
            return false;
        }

        return true;
    }

    public bool Evaluate(string expression, Func<string, object?> variableResolver) {
        if (string.IsNullOrWhiteSpace(expression)) return true;

        if (expression.Contains("||", StringComparison.Ordinal)) {
            var orParts = SplitOutsideQuotes(expression, "||");
            if (orParts.Count > 1) {
                foreach (var part in orParts)
                    if (this.Evaluate(part, variableResolver)) return true;
                return false;
            }
        }

        if (expression.Contains("&&", StringComparison.Ordinal)) {
            var andParts = SplitOutsideQuotes(expression, "&&");
            if (andParts.Count > 1) {
                foreach (var part in andParts)
                    if (!this.Evaluate(part, variableResolver)) return false;
                return true;
            }
        }

        return this.EvaluateAtomic(expression, variableResolver);
    }

    private bool EvaluateAtomic(string expression, Func<string, object?> variableResolver) {
        string op = string.Empty;
        string leftRaw = expression;
        string rightRaw = string.Empty;

        foreach (var knownOp in KnownOperators) {
            int idx = expression.IndexOf(knownOp, StringComparison.OrdinalIgnoreCase);
            if (idx != -1) {
                leftRaw = expression.Substring(0, idx).Trim();
                op = knownOp.Trim().ToUpperInvariant();
                rightRaw = expression.Substring(idx + knownOp.Length).Trim();
                break;
            }
        }

        if (string.IsNullOrEmpty(op)) {
            string trimmed = expression.Trim();
            bool invert = trimmed.StartsWith("!");
            string core = invert ? trimmed.Substring(1).Trim() : trimmed;

            object? val = this.ResolveValue(core, variableResolver);

            bool isTrue = false;
            if (val is bool b) isTrue = b;
            else if (val?.ToString()?.Equals("true", StringComparison.OrdinalIgnoreCase) == true) isTrue = true;

            return invert ? !isTrue : isTrue;
        }

        object? leftValue = this.ResolveValue(leftRaw, variableResolver);
        object? rightValue = this.ResolveValue(rightRaw, variableResolver);

        return Compare(leftValue, op, rightValue);
    }

    private object? ResolveValue(string raw, Func<string, object?> variableResolver) {
        if (string.Equals(raw, "null", StringComparison.OrdinalIgnoreCase)) return null;
        if (bool.TryParse(raw, out bool boolVal)) return boolVal;
        if (long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long longVal)) return longVal;
        if (double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double doubleVal)) return doubleVal;
        if (raw.Length >= 2 && raw.StartsWith("'") && raw.EndsWith("'")) return raw.Substring(1, raw.Length - 2);
        if (raw.Length >= 2 && raw.StartsWith("\"") && raw.EndsWith("\"")) return raw.Substring(1, raw.Length - 2);

        bool hasBraces = raw.StartsWith("{") && raw.EndsWith("}");
        string cleanVarName = hasBraces ? raw.Substring(1, raw.Length - 2) : raw;

        object? resolved = variableResolver(cleanVarName);
        if (resolved != null) return resolved;

        if (hasBraces ||
            cleanVarName.StartsWith("Var.", StringComparison.OrdinalIgnoreCase) ||
            cleanVarName.StartsWith("Event.", StringComparison.OrdinalIgnoreCase) ||
            cleanVarName.StartsWith("Bets.", StringComparison.OrdinalIgnoreCase)) {
            return null;
        }

        return raw;
    }

    private static bool Compare(object? left, string op, object? right) {
        if (op == "CONTAINS" && left is IEnumerable<string> list && right is string strRight)
            return list.Contains(strRight, StringComparer.OrdinalIgnoreCase);

        if (op == "NOT_CONTAINS" && left is IEnumerable<string> listNot && right is string strRightNot)
            return !listNot.Contains(strRightNot, StringComparer.OrdinalIgnoreCase);

        if (left == null || right == null) {
            if (op == "==" || op == "=") return left == right;
            if (op == "!=") return left != right;
            return false;
        }

        if (left is bool lBool && right is bool rBool) {
            return op switch {
                "==" or "=" => lBool == rBool,
                "!=" => lBool != rBool,
                _ => false
            };
        }

        string leftStr = Convert.ToString(left, CultureInfo.InvariantCulture) ?? string.Empty;
        string rightStr = Convert.ToString(right, CultureInfo.InvariantCulture) ?? string.Empty;

        if (long.TryParse(leftStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out long lVal) &&
            long.TryParse(rightStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out long rVal)) {
            return op switch {
                "==" or "=" => lVal == rVal,
                "!=" => lVal != rVal,
                ">" => lVal > rVal,
                ">=" => lVal >= rVal,
                "<" => lVal < rVal,
                "<=" => lVal <= rVal,
                _ => false
            };
        }

        if (double.TryParse(leftStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double ldVal) &&
            double.TryParse(rightStr, NumberStyles.Float, CultureInfo.InvariantCulture, out double rdVal)) {
            return op switch {
                "==" or "=" => Math.Abs(ldVal - rdVal) < 0.0001,
                "!=" => Math.Abs(ldVal - rdVal) >= 0.0001,
                ">" => ldVal > rdVal,
                ">=" => ldVal >= rdVal,
                "<" => ldVal < rdVal,
                "<=" => ldVal <= rdVal,
                _ => false
            };
        }

        return op switch {
            "==" or "=" => leftStr.Equals(rightStr, StringComparison.OrdinalIgnoreCase),
            "!=" => !leftStr.Equals(rightStr, StringComparison.OrdinalIgnoreCase),
            _ => false
        };
    }

    private static List<string> SplitOutsideQuotes(string input, string delimiter) {
        var segments = new List<string>();
        bool inSingleQuote = false;
        bool inDoubleQuote = false;
        int segmentStart = 0;

        for (int i = 0; i <= input.Length - delimiter.Length; i++) {
            char c = input[i];
            if (c == '\'' && !inDoubleQuote) inSingleQuote = !inSingleQuote;
            else if (c == '"' && !inSingleQuote) inDoubleQuote = !inDoubleQuote;

            if (inSingleQuote || inDoubleQuote) continue;
            if (!input.AsSpan(i, delimiter.Length).Equals(delimiter.AsSpan(), StringComparison.Ordinal)) continue;

            segments.Add(input.Substring(segmentStart, i - segmentStart).Trim());
            i += delimiter.Length - 1;
            segmentStart = i + 1;
        }

        if (segments.Count > 0)
            segments.Add(input.Substring(segmentStart).Trim());

        return segments;
    }
}