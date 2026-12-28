namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Linq;

public class PlaceBetHandler : IGameActionHandler {
    private IBetAmountParser amountParser;

    public string ActionType => "PlaceBet";

    public PlaceBetHandler(IBetAmountParser amountParser) {
        this.amountParser = amountParser;
    }

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        if (context.CurrentEvent == null || string.IsNullOrWhiteSpace(context.CurrentEvent.Sender)) return;

        string sender = context.CurrentEvent.Sender;
        GameChatChannel? sourceChannel = (context.CurrentEvent as ChatGameEvent)?.Channel;
        MessageAudience audience = action.Parameters.TryGetValue("Audience", out var rawAudience)
            ? MessageAudienceParser.Parse(rawAudience)
            : MessageAudience.Public;

        bool requireTarget = GetBoolParam(action, "RequireTarget", false);
        bool allowMultipleTargets = GetBoolParam(action, "AllowMultipleTargets", true);
        bool replaceExisting = GetBoolParam(action, "ReplaceExisting", false);
        bool autoRegister = GetBoolParam(action, "AutoRegisterParticipant", true);

        long defaultAmount = this.ResolveOptionalBound(action, "DefaultAmount", context, executionService, 100L);
        long minBet = this.ResolveOptionalBound(action, "MinBet", context, executionService, 1L);
        long maxBet = this.ResolveOptionalBound(action, "MaxBet", context, executionService, 999_999_999_999L);

        string rawArg1 = this.ResolveTokenOrDefault(action, "AmountSource", "{Event.Arg1}", context, executionService);
        string rawArg2 = this.ResolveTokenOrDefault(action, "TargetSource", "{Event.Arg2}", context, executionService);

        if (!this.TryResolveAmountAndTarget(rawArg1, rawArg2, requireTarget, defaultAmount, out long amount, out string targetOption)) {
            this.BroadcastOptionalMessage(action, "InvalidSyntaxMessage", context, executionService, audience, sender, sourceChannel);
            return;
        }

        if (amount < minBet || amount > maxBet) {
            this.BroadcastOptionalMessage(action, "OutOfBoundsMessage", context, executionService, audience, sender, sourceChannel);
            return;
        }

        if (!allowMultipleTargets) RemoveOtherTargetBets(context.ActiveBets, sender, targetOption);

        var existingBet = context.ActiveBets.FirstOrDefault(b =>
            b.PlayerName.Equals(sender, StringComparison.OrdinalIgnoreCase) &&
            b.TargetOption.Equals(targetOption, StringComparison.OrdinalIgnoreCase));

        if (existingBet != null) {
            long updatedAmount = replaceExisting ? amount : existingBet.Amount + amount;
            if (updatedAmount > maxBet) {
                this.BroadcastOptionalMessage(action, "OutOfBoundsMessage", context, executionService, audience, sender, sourceChannel);
                return;
            }
            existingBet.Amount = updatedAmount;
        }
        else {
            context.ActiveBets.Add(new PlayerBet {
                PlayerName = sender,
                Amount = amount,
                TargetOption = targetOption,
                PlacedAtUtc = DateTime.UtcNow
            });
        }

        if (autoRegister && !context.Participants.Contains(sender, StringComparer.OrdinalIgnoreCase)) {
            context.Participants.Add(sender);
            executionService.RequestParticipantsChange();
        }

        executionService.RequestBetsChange();

        if (action.Parameters.TryGetValue("ConfirmMessage", out var confirmTemplate) && !string.IsNullOrWhiteSpace(confirmTemplate)) {
            string msg = executionService.FormatString(confirmTemplate, context)
                .Replace("{Bet.Amount}", this.amountParser.Format(amount), StringComparison.OrdinalIgnoreCase)
                .Replace("{Bet.Target}", targetOption, StringComparison.OrdinalIgnoreCase);
            executionService.RequestBroadcast(msg, audience, sender, sourceChannel);
        }
    }

    private static void RemoveOtherTargetBets(List<PlayerBet> activeBets, string sender, string keptTarget) {
        activeBets.RemoveAll(b =>
            b.PlayerName.Equals(sender, StringComparison.OrdinalIgnoreCase) &&
            !b.TargetOption.Equals(keptTarget, StringComparison.OrdinalIgnoreCase));
    }

    private bool TryResolveAmountAndTarget(
        string arg1,
        string arg2,
        bool requireTarget,
        long defaultAmount,
        out long amount,
        out string targetOption) {

        amount = 0;
        targetOption = "main";

        string clean1 = arg1.Trim();
        string clean2 = arg2.Trim();

        if (!requireTarget) {
            if (string.IsNullOrEmpty(clean1)) {
                if (defaultAmount <= 0) return false;
                amount = defaultAmount;
                return true;
            }

            if (!this.amountParser.TryParse(clean1, out amount)) return false;
            if (!string.IsNullOrEmpty(clean2)) targetOption = clean2;
            return true;
        }

        if (string.IsNullOrEmpty(clean1) && string.IsNullOrEmpty(clean2)) return false;

        if (!string.IsNullOrEmpty(clean1) && string.IsNullOrEmpty(clean2)) {
            if (defaultAmount <= 0) return false;
            amount = defaultAmount;
            targetOption = clean1;
            return true;
        }

        bool arg2HasUnit = HasAmountUnitSuffix(clean2);
        bool arg1IsAmount = this.amountParser.TryParse(clean1, out long parsedArg1);
        bool arg2IsAmount = this.amountParser.TryParse(clean2, out long parsedArg2);

        if (arg2IsAmount && (arg2HasUnit || !arg1IsAmount)) {
            amount = parsedArg2;
            targetOption = clean1;
            return true;
        }

        if (arg1IsAmount) {
            amount = parsedArg1;
            targetOption = clean2;
            return true;
        }

        if (arg2IsAmount) {
            amount = parsedArg2;
            targetOption = clean1;
            return true;
        }

        return false;
    }

    private static bool HasAmountUnitSuffix(string token) {
        if (string.IsNullOrEmpty(token)) return false;
        return token.EndsWith("k", StringComparison.OrdinalIgnoreCase) ||
               token.EndsWith("m", StringComparison.OrdinalIgnoreCase) ||
               token.EndsWith("gil", StringComparison.OrdinalIgnoreCase) ||
               token.EndsWith("g", StringComparison.OrdinalIgnoreCase);
    }

    private string ResolveTokenOrDefault(
        GameActionConfig action,
        string paramKey,
        string fallbackTemplate,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        string template = action.Parameters.TryGetValue(paramKey, out var val) ? val : fallbackTemplate;
        return executionService.FormatString(template, context);
    }

    private long ResolveOptionalBound(
        GameActionConfig action,
        string paramKey,
        GameSessionContext context,
        IGameActionExecutionService executionService,
        long fallback) {

        if (!action.Parameters.TryGetValue(paramKey, out var raw) || string.IsNullOrWhiteSpace(raw)) return fallback;

        string formatted = executionService.FormatString(raw, context);
        return this.amountParser.TryParse(formatted, out long parsed) ? parsed : fallback;
    }

    private void BroadcastOptionalMessage(
        GameActionConfig action,
        string paramKey,
        GameSessionContext context,
        IGameActionExecutionService executionService,
        MessageAudience audience,
        string sender,
        GameChatChannel? sourceChannel) {

        if (!action.Parameters.TryGetValue(paramKey, out var rawMsg) || string.IsNullOrWhiteSpace(rawMsg)) return;
        executionService.RequestBroadcast(executionService.FormatString(rawMsg, context), audience, sender, sourceChannel);
    }

    private static bool GetBoolParam(GameActionConfig action, string key, bool fallback) {
        if (!action.Parameters.TryGetValue(key, out var raw)) return fallback;
        return bool.TryParse(raw, out bool parsed) ? parsed : fallback;
    }
}