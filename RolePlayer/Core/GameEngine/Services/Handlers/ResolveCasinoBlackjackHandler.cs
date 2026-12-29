namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Globalization;

public class ResolveCasinoBlackjackHandler : IGameActionHandler {
    private sealed class BlackjackHandState {
        public string PlayerName { get; init; } = string.Empty;
        public List<int> Cards { get; } = new();
        public bool IsStanding { get; set; }
        public bool IsBusted { get; set; }
        public bool IsDoubled { get; set; }
        public bool PendingDouble { get; set; }
        public bool IsSettled { get; set; }
    }

    private IBetAmountParser amountParser;

    public string ActionType => "ResolveCasinoBlackjack";

    public ResolveCasinoBlackjackHandler(IBetAmountParser amountParser) {
        this.amountParser = amountParser;
    }

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        string mode = action.Parameters.TryGetValue("Mode", out var m)
            ? executionService.FormatString(m, context).Trim()
            : "PlayerHit";

        string prefix = action.Parameters.TryGetValue("ResultPrefix", out var pfx) && !string.IsNullOrWhiteSpace(pfx)
            ? pfx.Trim()
            : "[Blackjack]";

        var hands = GetOrCreateHands(context);
        var dealerCards = GetOrCreateDealerCards(context);

        if (mode.Equals("InitRound", StringComparison.OrdinalIgnoreCase)) {
            this.HandleInitRound(context, hands, dealerCards, prefix, executionService);
            return;
        }

        if (mode.Equals("PlayerHit", StringComparison.OrdinalIgnoreCase) || mode.Equals("PlayerDouble", StringComparison.OrdinalIgnoreCase)) {
            bool isDouble = mode.Equals("PlayerDouble", StringComparison.OrdinalIgnoreCase);
            MessageAudience audience = action.Parameters.TryGetValue("Audience", out var rawAud)
                ? MessageAudienceParser.Parse(rawAud)
                : MessageAudience.Public;

            if (isDouble && context.CurrentEvent is ChatGameEvent) {
                this.HandlePlayerDoubleCommand(context, hands, prefix, audience, executionService);
                return;
            }

            this.HandlePlayerDraw(context, hands, isDouble, prefix, audience, executionService);
            return;
        }

        if (mode.Equals("PlayerStand", StringComparison.OrdinalIgnoreCase)) {
            MessageAudience audience = action.Parameters.TryGetValue("Audience", out var rawAud)
                ? MessageAudienceParser.Parse(rawAud)
                : MessageAudience.Public;
            this.HandlePlayerStand(context, hands, prefix, audience, executionService);
            return;
        }

        if (mode.Equals("DealerDraw", StringComparison.OrdinalIgnoreCase)) {
            this.HandleDealerDraw(context, hands, dealerCards, prefix, executionService);
            return;
        }

        if (mode.Equals("Settle", StringComparison.OrdinalIgnoreCase))
            this.HandleSettle(action, context, hands, dealerCards, prefix, executionService);
    }

    private void HandleInitRound(
        GameSessionContext context,
        Dictionary<string, BlackjackHandState> hands,
        List<int> dealerCards,
        string prefix,
        IGameActionExecutionService executionService) {

        hands.Clear();
        dealerCards.Clear();
        context.LastRoundPayouts.Clear();

        foreach (var bet in context.ActiveBets) {
            if (!hands.TryGetValue(bet.PlayerName, out var hand)) {
                hand = new BlackjackHandState { PlayerName = bet.PlayerName };
                hands[bet.PlayerName] = hand;
            }
        }

        context.Variables["bj_dealer_total"] = 0;
        context.Variables["bj_dealer_busted"] = false;
        context.Variables["bj_all_done"] = hands.Count == 0;
        context.Variables["bj_last_player"] = string.Empty;
        context.Variables["bj_last_total"] = 0;
        context.Variables["bj_last_busted"] = false;

        if (hands.Count > 0) {
            string names = string.Join(", ", hands.Keys);
            executionService.RequestBroadcast($"{prefix} Bets locked for: {names}. Roll /random 13 to draw cards, then !double or !stand!");
        }
    }

    private void HandlePlayerDoubleCommand(
        GameSessionContext context,
        Dictionary<string, BlackjackHandState> hands,
        string prefix,
        MessageAudience audience,
        IGameActionExecutionService executionService) {

        string playerName = context.CurrentEvent?.Sender ?? string.Empty;
        if (string.IsNullOrWhiteSpace(playerName)) return;

        var chatEvent = context.CurrentEvent as ChatGameEvent;
        var sourceChannel = chatEvent?.Channel;
        if (chatEvent != null && chatEvent.Arguments.Count > 0) {
            executionService.RequestBroadcast($"{prefix} !double takes no arguments (it doubles your full current bet).", audience, playerName, sourceChannel);
            return;
        }

        if (!HasActiveBet(context, playerName)) {
            executionService.RequestBroadcast($"{prefix} {playerName}, you have no active bet this round.", audience, playerName, sourceChannel);
            return;
        }

        if (!hands.TryGetValue(playerName, out var hand)) {
            hand = new BlackjackHandState { PlayerName = playerName };
            hands[playerName] = hand;
        }

        if (hand.IsBusted) {
            executionService.RequestBroadcast($"{prefix} {playerName}, you have already busted this round.", audience, playerName, sourceChannel);
            return;
        }

        if (hand.IsStanding) {
            executionService.RequestBroadcast($"{prefix} {playerName}, you are already standing.", audience, playerName, sourceChannel);
            return;
        }

        if (hand.IsDoubled) {
            executionService.RequestBroadcast($"{prefix} {playerName}, you have already doubled down this round.", audience, playerName, sourceChannel);
            return;
        }

        hand.IsDoubled = true;
        hand.PendingDouble = true;
        long newTotalBet = 0L;
        foreach (var bet in context.ActiveBets) {
            if (bet.PlayerName.Equals(playerName, StringComparison.OrdinalIgnoreCase)) {
                bet.Amount *= 2;
                newTotalBet += bet.Amount;
            }
        }

        executionService.RequestBetsChange();
        executionService.RequestBroadcast(
            $"{prefix} {playerName} doubles down ({this.amountParser.Format(newTotalBet)}g)! Roll /random 13 once for your final card.",
            audience,
            playerName,
            sourceChannel);
    }

    private void HandlePlayerDraw(
        GameSessionContext context,
        Dictionary<string, BlackjackHandState> hands,
        bool isDouble,
        string prefix,
        MessageAudience audience,
        IGameActionExecutionService executionService) {

        if (context.CurrentEvent is not DiceRollGameEvent diceEvent) return;

        string playerName = context.CurrentEvent.Sender;
        if (string.IsNullOrWhiteSpace(playerName)) return;

        if (!HasActiveBet(context, playerName)) return;

        if (!hands.TryGetValue(playerName, out var hand)) {
            hand = new BlackjackHandState { PlayerName = playerName };
            hands[playerName] = hand;
        }

        if (hand.IsStanding || hand.IsBusted) return;

        int card = Math.Clamp(diceEvent.Roll, 1, 13);
        hand.Cards.Add(card);

        if (hand.PendingDouble) {
            hand.PendingDouble = false;
            hand.IsStanding = true;
        }
        else if (isDouble && !hand.IsDoubled) {
            hand.IsDoubled = true;
            foreach (var bet in context.ActiveBets) {
                if (bet.PlayerName.Equals(playerName, StringComparison.OrdinalIgnoreCase))
                    bet.Amount *= 2;
            }
            hand.IsStanding = true;
            executionService.RequestBetsChange();
        }

        int total = CalculateBestTotal(hand.Cards);
        bool isBust = total > 21;
        if (isBust) {
            hand.IsBusted = true;
            hand.IsStanding = true;
        }

        context.Variables["bj_last_player"] = playerName;
        context.Variables["bj_last_total"] = total;
        context.Variables["bj_last_busted"] = isBust;
        context.Variables["bj_all_done"] = AreAllHandsFinished(hands);

        string cardsStr = FormatCards(hand.Cards);
        string statusTag = isBust
            ? " (BUST!)"
            : (total == 21 ? " (21!)" : (hand.IsStanding ? " [Stand]" : string.Empty));

        executionService.RequestBroadcast($"{prefix} {playerName} draws {FormatCard(card)} -> [{cardsStr}] = {total}{statusTag}", audience, playerName);
    }

    private void HandlePlayerStand(
        GameSessionContext context,
        Dictionary<string, BlackjackHandState> hands,
        string prefix,
        MessageAudience audience,
        IGameActionExecutionService executionService) {

        string playerName = context.CurrentEvent?.Sender ?? string.Empty;
        if (string.IsNullOrWhiteSpace(playerName)) return;

        var chatEvent = context.CurrentEvent as ChatGameEvent;
        var sourceChannel = chatEvent?.Channel;
        if (chatEvent != null && chatEvent.Arguments.Count > 0) {
            executionService.RequestBroadcast($"{prefix} !stand takes no arguments.", audience, playerName, sourceChannel);
            return;
        }

        if (!HasActiveBet(context, playerName)) {
            executionService.RequestBroadcast($"{prefix} {playerName}, you have no active bet this round.", audience, playerName, sourceChannel);
            return;
        }

        if (!hands.TryGetValue(playerName, out var hand)) {
            hand = new BlackjackHandState { PlayerName = playerName };
            hands[playerName] = hand;
        }

        hand.IsStanding = true;
        hand.PendingDouble = false;
        int total = CalculateBestTotal(hand.Cards);

        context.Variables["bj_last_player"] = playerName;
        context.Variables["bj_last_total"] = total;
        context.Variables["bj_all_done"] = AreAllHandsFinished(hands);

        executionService.RequestBroadcast($"{prefix} {playerName} stands at {total} [{FormatCards(hand.Cards)}].", audience, playerName, sourceChannel);
    }

    private void HandleDealerDraw(
        GameSessionContext context,
        Dictionary<string, BlackjackHandState> hands,
        List<int> dealerCards,
        string prefix,
        IGameActionExecutionService executionService) {

        if (context.CurrentEvent is not DiceRollGameEvent diceEvent) return;

        if (CalculateBestTotal(dealerCards) >= 17) return;

        int card = Math.Clamp(diceEvent.Roll, 1, 13);
        dealerCards.Add(card);

        int dealerTotal = CalculateBestTotal(dealerCards);
        bool dealerBust = dealerTotal > 21;

        context.Variables["bj_dealer_total"] = dealerTotal;
        context.Variables["bj_dealer_busted"] = dealerBust;
        context.Variables["bj_all_done"] = AreAllHandsFinished(hands);

        string status = dealerBust ? " (Dealer BUST!)" : (dealerTotal >= 17 ? " (Dealer stands)" : " (Dealer draws again)");
        executionService.RequestBroadcast($"{prefix} Dealer draws {FormatCard(card)} -> [{FormatCards(dealerCards)}] = {dealerTotal}{status}");

        if (!dealerBust && dealerTotal < 17) {
            executionService.RequestHostDiceRoll(13, 1);
        }
    }

    private void HandleSettle(
        GameActionConfig action,
        GameSessionContext context,
        Dictionary<string, BlackjackHandState> hands,
        List<int> dealerCards,
        string prefix,
        IGameActionExecutionService executionService) {

        int dealerTotal = CalculateBestTotal(dealerCards);
        bool dealerBust = dealerTotal > 21;
        bool dealerNaturalBj = IsNaturalBlackjack(dealerCards);

        double blackjackMultiplier = this.GetDoubleParam(action, "BlackjackMultiplier", 2.5, context, executionService);
        double winMultiplier = this.GetDoubleParam(action, "WinMultiplier", 2.0, context, executionService);
        double pushMultiplier = this.GetDoubleParam(action, "PushMultiplier", 1.0, context, executionService);

        context.Variables["bj_dealer_total"] = dealerTotal;
        context.Variables["bj_dealer_busted"] = dealerBust;
        context.LastRoundPayouts.Clear();

        var betByPlayer = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var bet in context.ActiveBets) {
            betByPlayer.TryGetValue(bet.PlayerName, out long existing);
            betByPlayer[bet.PlayerName] = existing + bet.Amount;
        }

        var outcomeSummaries = new List<string>();

        foreach (var kvp in betByPlayer) {
            string playerName = kvp.Key;
            long stake = kvp.Value;

            hands.TryGetValue(playerName, out var hand);
            var playerCards = hand?.Cards ?? new List<int>();
            int playerTotal = CalculateBestTotal(playerCards);
            bool playerBust = playerTotal > 21;
            bool playerNaturalBj = IsNaturalBlackjack(playerCards);

            long payout = 0L;
            string label = "Loss";

            if (playerCards.Count == 0) {
                payout = stake;
                label = "No Hand (Refund)";
            }
            else if (playerBust) {
                payout = 0L;
                label = $"Bust ({playerTotal})";
            }
            else if (playerNaturalBj && !dealerNaturalBj) {
                payout = (long)Math.Round(stake * blackjackMultiplier);
                label = "Blackjack!";
            }
            else if (dealerNaturalBj && !playerNaturalBj) {
                payout = 0L;
                label = "Dealer BJ";
            }
            else if (dealerBust || playerTotal > dealerTotal) {
                payout = (long)Math.Round(stake * winMultiplier);
                label = $"Win ({playerTotal} vs {dealerTotal})";
            }
            else if (playerTotal == dealerTotal) {
                payout = (long)Math.Round(stake * pushMultiplier);
                label = $"Push ({playerTotal})";
            }
            else {
                payout = 0L;
                label = $"Loss ({playerTotal} vs {dealerTotal})";
            }

            context.LastRoundPayouts.Add(new PayoutRecord {
                PlayerName = playerName,
                BetDescription = $"[{FormatCards(playerCards)}] = {playerTotal}",
                StakeAmount = stake,
                TotalPayout = payout,
                OutcomeLabel = label
            });

            if (payout > 0)
                outcomeSummaries.Add($"{playerName}: {label} -> {this.amountParser.Format(payout)}g");
            else
                outcomeSummaries.Add($"{playerName}: {label}");
        }

        string dealerSummary = dealerCards.Count > 0 ? $"{dealerTotal} [{FormatCards(dealerCards)}]" : "0";

        context.ActiveBets.Clear();
        hands.Clear();
        dealerCards.Clear();
        executionService.RequestBetsChange();
        executionService.RequestPayoutsRecorded(context.LastRoundPayouts.ToArray());

        string playersSummary = outcomeSummaries.Count > 0 ? string.Join(" | ", outcomeSummaries) : "No bets";
        executionService.RequestBroadcast($"{prefix} Final — Dealer: {dealerSummary} || {playersSummary}");
    }

    private static bool HasActiveBet(GameSessionContext context, string playerName) {
        for (int i = 0; i < context.ActiveBets.Count; i++) {
            if (context.ActiveBets[i].PlayerName.Equals(playerName, StringComparison.OrdinalIgnoreCase) &&
                context.ActiveBets[i].Amount > 0L) {
                return true;
            }
        }
        return false;
    }

    private static int CalculateBestTotal(IReadOnlyList<int> cards) {
        int total = 0;
        int aces = 0;

        for (int i = 0; i < cards.Count; i++) {
            int rank = cards[i];
            if (rank == 1) {
                total += 11;
                aces++;
            }
            else if (rank >= 10) {
                total += 10;
            }
            else {
                total += rank;
            }
        }

        while (total > 21 && aces > 0) {
            total -= 10;
            aces--;
        }

        return total;
    }

    private static bool IsNaturalBlackjack(IReadOnlyList<int> cards) {
        if (cards.Count != 2) return false;
        bool hasAce = cards[0] == 1 || cards[1] == 1;
        bool hasTenValue = cards[0] >= 10 || cards[1] >= 10;
        return hasAce && hasTenValue;
    }

    private static bool AreAllHandsFinished(Dictionary<string, BlackjackHandState> hands) {
        if (hands.Count == 0) return true;
        foreach (var hand in hands.Values) {
            if (!hand.IsStanding && !hand.IsBusted) return false;
        }
        return true;
    }

    private static string FormatCard(int rank) {
        return rank switch {
            1 => "A",
            11 => "J",
            12 => "Q",
            13 => "K",
            _ => rank.ToString(CultureInfo.InvariantCulture)
        };
    }

    private static string FormatCards(IReadOnlyList<int> cards) {
        if (cards.Count == 0) return "-";
        var formatted = new string[cards.Count];
        for (int i = 0; i < cards.Count; i++) formatted[i] = FormatCard(cards[i]);
        return string.Join(" ", formatted);
    }

    private double GetDoubleParam(
        GameActionConfig action,
        string key,
        double fallback,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        if (!action.Parameters.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw)) return fallback;
        string formatted = executionService.FormatString(raw, context).Replace(',', '.');
        return double.TryParse(formatted, NumberStyles.Float, CultureInfo.InvariantCulture, out double val) && val >= 0.0
            ? val
            : fallback;
    }

    private static Dictionary<string, BlackjackHandState> GetOrCreateHands(GameSessionContext context) {
        if (context.Variables.TryGetValue("__bj_hands", out var existing) && existing is Dictionary<string, BlackjackHandState> map)
            return map;

        var created = new Dictionary<string, BlackjackHandState>(StringComparer.OrdinalIgnoreCase);
        context.Variables["__bj_hands"] = created;
        return created;
    }

    private static List<int> GetOrCreateDealerCards(GameSessionContext context) {
        if (context.Variables.TryGetValue("__bj_dealer_cards", out var existing) && existing is List<int> list)
            return list;

        var created = new List<int>();
        context.Variables["__bj_dealer_cards"] = created;
        return created;
    }
}