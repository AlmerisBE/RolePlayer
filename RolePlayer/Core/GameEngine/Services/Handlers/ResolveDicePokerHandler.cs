namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public class ResolveDicePokerHandler : IGameActionHandler {
    private sealed class PokerHandState {
        public string PlayerName { get; init; } = string.Empty;
        public List<int> Dice { get; } = new();
        public int ExpectedDrawCount { get; set; } = 5;
        public bool IsRerolling { get; set; }
        public bool IsDone { get; set; }
        public int HandRank { get; set; }
        public int TieBreaker { get; set; }
        public string HandLabel { get; set; } = string.Empty;
    }

    private IBetAmountParser amountParser;

    public string ActionType => "ResolveDicePoker";

    public ResolveDicePokerHandler(IBetAmountParser amountParser) {
        this.amountParser = amountParser;
    }

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        string mode = action.Parameters.TryGetValue("Mode", out var m)
            ? executionService.FormatString(m, context).Trim()
            : "RollDice";

        string prefix = action.Parameters.TryGetValue("ResultPrefix", out var pfx) && !string.IsNullOrWhiteSpace(pfx)
            ? pfx.Trim()
            : "[Dice Poker]";

        int diceSides = this.GetIntParam(action, "DiceSides", 6, context, executionService, 2, 999);
        int handSize = this.GetIntParam(action, "HandSize", 5, context, executionService, 3, 6);

        var hands = GetOrCreateHands(context);

        MessageAudience audience = action.Parameters.TryGetValue("Audience", out var rawAud)
            ? MessageAudienceParser.Parse(rawAud)
            : MessageAudience.Public;

        if (mode.Equals("InitRound", StringComparison.OrdinalIgnoreCase)) {
            this.HandleInitRound(context, hands, handSize, prefix, executionService);
            return;
        }

        if (mode.Equals("RollDice", StringComparison.OrdinalIgnoreCase)) {
            this.HandleRollDice(context, hands, diceSides, handSize, prefix, audience, executionService);
            return;
        }

        if (mode.Equals("RequestReroll", StringComparison.OrdinalIgnoreCase)) {
            this.HandleRequestReroll(context, hands, handSize, prefix, audience, executionService);
            return;
        }

        if (mode.Equals("Stand", StringComparison.OrdinalIgnoreCase)) {
            this.HandleStand(context, hands, prefix, audience, executionService);
            return;
        }

        if (mode.Equals("Settle", StringComparison.OrdinalIgnoreCase))
            this.HandleSettle(action, context, hands, prefix, executionService);
    }

    private void HandleInitRound(
        GameSessionContext context,
        Dictionary<string, PokerHandState> hands,
        int handSize,
        string prefix,
        IGameActionExecutionService executionService) {

        hands.Clear();
        context.LastRoundPayouts.Clear();

        foreach (var bet in context.ActiveBets) {
            if (!hands.TryGetValue(bet.PlayerName, out var state)) {
                state = new PokerHandState {
                    PlayerName = bet.PlayerName,
                    ExpectedDrawCount = handSize
                };
                hands[bet.PlayerName] = state;
            }
        }

        context.Variables["poker_all_ready"] = hands.Count == 0;
        context.Variables["poker_winner"] = string.Empty;
        context.Variables["poker_last_player"] = string.Empty;
        context.Variables["poker_last_hand"] = string.Empty;

        if (hands.Count > 0) {
            string roster = string.Join(", ", hands.Keys);
            executionService.RequestBroadcast($"{prefix} Bets locked for {roster}! Roll /random 6 {handSize} times for your initial hand.");
        }
    }

    private void HandleRollDice(
        GameSessionContext context,
        Dictionary<string, PokerHandState> hands,
        int diceSides,
        int handSize,
        string prefix,
        MessageAudience audience,
        IGameActionExecutionService executionService) {

        if (context.CurrentEvent is not DiceRollGameEvent diceEvent) return;

        string playerName = diceEvent.Sender;
        if (string.IsNullOrWhiteSpace(playerName)) return;

        if (!HasActiveBet(context, playerName)) return;

        if (!hands.TryGetValue(playerName, out var hand)) {
            hand = new PokerHandState {
                PlayerName = playerName,
                ExpectedDrawCount = handSize
            };
            hands[playerName] = hand;
        }

        if (hand.IsDone) return;

        int rolled = Math.Clamp(diceEvent.Roll, 1, diceSides);

        if (hand.IsRerolling) {
            int slotIndex = this.DequeueNextRerollIndex(context, playerName, hand.Dice.Count);
            if (slotIndex >= 0 && slotIndex < hand.Dice.Count)
                hand.Dice[slotIndex] = rolled;
            else if (hand.Dice.Count < handSize)
                hand.Dice.Add(rolled);

            hand.ExpectedDrawCount = Math.Max(0, hand.ExpectedDrawCount - 1);

            if (hand.ExpectedDrawCount > 0) return;

            hand.IsRerolling = false;
            hand.IsDone = true;
            EvaluateHand(hand);
            context.Variables["poker_all_ready"] = AreAllHandsReady(hands);
            context.Variables["poker_last_player"] = playerName;
            context.Variables["poker_last_hand"] = hand.HandLabel;

            executionService.RequestBroadcast($"{prefix} {playerName} final hand: [{FormatHand(hand.Dice)}] -> {hand.HandLabel}!", audience, playerName);
            return;
        }

        if (hand.Dice.Count >= handSize) return;

        hand.Dice.Add(rolled);
        hand.ExpectedDrawCount = Math.Max(0, handSize - hand.Dice.Count);

        if (hand.Dice.Count < handSize) return;

        EvaluateHand(hand);
        context.Variables["poker_last_player"] = playerName;
        context.Variables["poker_last_hand"] = hand.HandLabel;

        executionService.RequestBroadcast($"{prefix} {playerName} dealt [{FormatHand(hand.Dice)}] ({hand.HandLabel}). Type !reroll 1 3... or !stand.", audience, playerName);
    }

    private void HandleRequestReroll(
        GameSessionContext context,
        Dictionary<string, PokerHandState> hands,
        int handSize,
        string prefix,
        MessageAudience audience,
        IGameActionExecutionService executionService) {

        if (context.CurrentEvent is not ChatGameEvent chatEvent) return;

        string playerName = chatEvent.Sender;
        if (string.IsNullOrWhiteSpace(playerName)) return;

        if (!HasActiveBet(context, playerName)) {
            executionService.RequestBroadcast($"{prefix} {playerName}, you have no active buy-in this round.", audience, playerName, chatEvent.Channel);
            return;
        }

        if (!hands.TryGetValue(playerName, out var hand) || hand.Dice.Count != handSize) {
            executionService.RequestBroadcast($"{prefix} {playerName}, roll all {handSize} dice first before using !reroll.", audience, playerName, chatEvent.Channel);
            return;
        }

        if (hand.IsDone || hand.IsRerolling) return;

        var tokens = chatEvent.RawArguments.Split(new[] { ' ', ',' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (tokens.Length == 0) {
            executionService.RequestBroadcast($"{prefix} Specify dice slots to reroll (e.g. !reroll 1 3 5, values 1..{handSize}) or type !stand.", audience, playerName, chatEvent.Channel);
            return;
        }

        var queue = new Queue<int>();
        foreach (string token in tokens) {
            if (!int.TryParse(token, NumberStyles.Integer, CultureInfo.InvariantCulture, out int oneBasedIdx) ||
                oneBasedIdx < 1 || oneBasedIdx > hand.Dice.Count) {
                executionService.RequestBroadcast($"{prefix} Invalid slot '{token}'. Use !reroll with positions 1..{handSize} (e.g. !reroll 1 3 5) or !stand.", audience, playerName, chatEvent.Channel);
                return;
            }

            int zeroBased = oneBasedIdx - 1;
            if (!queue.Contains(zeroBased)) queue.Enqueue(zeroBased);
        }

        StoreRerollQueue(context, playerName, queue);
        hand.IsRerolling = true;
        hand.ExpectedDrawCount = queue.Count;
        context.Variables["poker_all_ready"] = false;

        string positionsText = string.Join(", ", queue.Select(i => (i + 1).ToString(CultureInfo.InvariantCulture)));
        executionService.RequestBroadcast($"{prefix} {playerName} rerolling slot(s) [{positionsText}]: roll /random 6 {queue.Count} time(s)!", audience, playerName, chatEvent.Channel);
    }

    private void HandleStand(
        GameSessionContext context,
        Dictionary<string, PokerHandState> hands,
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
            executionService.RequestBroadcast($"{prefix} {playerName}, you have no active buy-in this round.", audience, playerName, sourceChannel);
            return;
        }

        if (!hands.TryGetValue(playerName, out var hand) || hand.Dice.Count == 0) {
            executionService.RequestBroadcast($"{prefix} {playerName}, roll your dice before standing.", audience, playerName, sourceChannel);
            return;
        }

        hand.IsDone = true;
        hand.IsRerolling = false;
        hand.ExpectedDrawCount = 0;
        EvaluateHand(hand);
        context.Variables["poker_all_ready"] = AreAllHandsReady(hands);
        executionService.RequestBroadcast($"{prefix} {playerName} stands with [{FormatHand(hand.Dice)}] ({hand.HandLabel}).", audience, playerName, sourceChannel);
    }

    private void HandleSettle(
        GameActionConfig action,
        GameSessionContext context,
        Dictionary<string, PokerHandState> hands,
        string prefix,
        IGameActionExecutionService executionService) {

        var betByPlayer = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        foreach (var bet in context.ActiveBets) {
            betByPlayer.TryGetValue(bet.PlayerName, out long existing);
            betByPlayer[bet.PlayerName] = existing + bet.Amount;
        }

        long totalPool = betByPlayer.Values.Sum();
        context.LastRoundPayouts.Clear();

        var evaluatedHands = new List<PokerHandState>();
        foreach (var kvp in betByPlayer) {
            if (!hands.TryGetValue(kvp.Key, out var hand)) {
                hand = new PokerHandState { PlayerName = kvp.Key };
                hands[kvp.Key] = hand;
            }

            if (hand.Dice.Count > 0) EvaluateHand(hand);
            evaluatedHands.Add(hand);
        }

        int bestRank = evaluatedHands.Count > 0 ? evaluatedHands.Max(h => h.HandRank) : 0;
        var rankContenders = evaluatedHands.Where(h => h.HandRank == bestRank).ToList();
        int bestTie = rankContenders.Count > 0 ? rankContenders.Max(h => h.TieBreaker) : 0;
        var winners = rankContenders.Where(h => h.TieBreaker == bestTie && h.HandRank > 0).ToList();

        int rakePercent = this.GetIntParam(action, "HouseRakePercent", 0, context, executionService, 0, 50);
        long houseCut = winners.Count > 0 && evaluatedHands.Count >= 2 && rakePercent > 0 && totalPool > 0
            ? (long)Math.Floor(totalPool * (rakePercent / 100.0))
            : 0L;
        long distributablePool = Math.Max(0L, totalPool - houseCut);

        long perWinnerPayout = winners.Count > 0 ? distributablePool / winners.Count : 0L;
        long remainder = winners.Count > 0 ? distributablePool % winners.Count : 0L;

        var winnerNames = new List<string>(winners.Count);

        for (int i = 0; i < evaluatedHands.Count; i++) {
            var hand = evaluatedHands[i];
            long stake = betByPlayer[hand.PlayerName];
            int winnerIdx = winners.FindIndex(w => w.PlayerName.Equals(hand.PlayerName, StringComparison.OrdinalIgnoreCase));
            bool isWinner = winnerIdx >= 0;

            // PvP shared pot: if no valid hand was rolled at all, refund stakes so bank net stays 0g.
            long payout = winners.Count == 0
                ? stake
                : (isWinner ? perWinnerPayout + (winnerIdx == 0 ? remainder : 0L) : 0L);

            if (isWinner) winnerNames.Add($"{hand.PlayerName} ({hand.HandLabel})");

            string desc = hand.Dice.Count > 0
                ? $"[{FormatHand(hand.Dice)}] {hand.HandLabel}"
                : "No hand rolled";

            string outcome = winners.Count == 0
                ? "Refund (No Hand)"
                : (isWinner ? "Winner" : (string.IsNullOrEmpty(hand.HandLabel) ? "No Hand" : hand.HandLabel));

            context.LastRoundPayouts.Add(new PayoutRecord {
                PlayerName = hand.PlayerName,
                BetDescription = desc,
                StakeAmount = stake,
                TotalPayout = payout,
                OutcomeLabel = outcome
            });
        }

        context.ActiveBets.Clear();
        hands.Clear();
        executionService.RequestBetsChange();
        executionService.RequestPayoutsRecorded(context.LastRoundPayouts.ToArray(), houseCut);

        string rakeSuffix = houseCut > 0 ? $" | Bank: +{this.amountParser.Format(houseCut)}g" : string.Empty;
        string winnerSummary = winnerNames.Count > 0
            ? $"Winner(s): {string.Join(", ", winnerNames)} -> {this.amountParser.Format(perWinnerPayout)}g each ({this.amountParser.Format(distributablePool)}g pot{rakeSuffix})!"
            : $"No valid hands rolled — stakes refunded ({this.amountParser.Format(totalPool)}g pot).";

        context.Variables["poker_winner"] = winnerNames.Count > 0 ? string.Join(", ", winnerNames) : string.Empty;
        context.Variables["poker_all_ready"] = false;
        executionService.RequestBroadcast($"{prefix} {winnerSummary}");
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

    private static void EvaluateHand(PokerHandState hand) {
        if (hand.Dice.Count == 0) {
            hand.HandRank = 0;
            hand.TieBreaker = 0;
            hand.HandLabel = "Empty";
            return;
        }

        var counts = new Dictionary<int, int>();
        foreach (int d in hand.Dice) {
            if (d < 1) continue;
            counts.TryGetValue(d, out int existing);
            counts[d] = existing + 1;
        }

        if (counts.Count == 0) {
            hand.HandRank = 0;
            hand.TieBreaker = 0;
            hand.HandLabel = "Empty";
            return;
        }

        var groups = counts.Select(kvp => (Face: kvp.Key, Count: kvp.Value)).ToList();
        groups.Sort((a, b) => {
            int cmp = b.Count.CompareTo(a.Count);
            return cmp != 0 ? cmp : b.Face.CompareTo(a.Face);
        });

        bool isStraight = false;
        int straightHigh = 0;
        if (hand.Dice.Count == 5 && counts.Count == 5) {
            var distinctFaces = counts.Keys.OrderBy(f => f).ToList();
            bool contiguous = true;
            for (int i = 1; i < distinctFaces.Count; i++) {
                if (distinctFaces[i] != distinctFaces[i - 1] + 1) {
                    contiguous = false;
                    break;
                }
            }
            if (contiguous) {
                isStraight = true;
                straightHigh = distinctFaces[4];
            }
        }

        int topCount = groups[0].Count;
        int secondCount = groups.Count > 1 ? groups[1].Count : 0;
        int fullTieBreaker = ComputeFullTieBreaker(groups);

        if (topCount >= 5) {
            hand.HandRank = 8;
            hand.TieBreaker = groups[0].Face;
            hand.HandLabel = $"Five {FormatFace(groups[0].Face)}s";
            return;
        }

        if (topCount == 4) {
            hand.HandRank = 7;
            hand.TieBreaker = fullTieBreaker;
            hand.HandLabel = $"Four {FormatFace(groups[0].Face)}s";
            return;
        }

        if (topCount == 3 && secondCount == 2) {
            hand.HandRank = 6;
            hand.TieBreaker = fullTieBreaker;
            hand.HandLabel = $"Full House ({FormatFace(groups[0].Face)}s full of {FormatFace(groups[1].Face)}s)";
            return;
        }

        if (isStraight) {
            hand.HandRank = 5;
            hand.TieBreaker = straightHigh;
            hand.HandLabel = $"Straight ({FormatFace(straightHigh)} high)";
            return;
        }

        if (topCount == 3) {
            hand.HandRank = 4;
            hand.TieBreaker = fullTieBreaker;
            hand.HandLabel = $"Three {FormatFace(groups[0].Face)}s";
            return;
        }

        if (topCount == 2 && secondCount == 2) {
            hand.HandRank = 3;
            hand.TieBreaker = fullTieBreaker;
            hand.HandLabel = $"Two Pair ({FormatFace(groups[0].Face)}s & {FormatFace(groups[1].Face)}s)";
            return;
        }

        if (topCount == 2) {
            hand.HandRank = 2;
            hand.TieBreaker = fullTieBreaker;
            hand.HandLabel = $"Pair of {FormatFace(groups[0].Face)}s";
            return;
        }

        hand.HandRank = 1;
        hand.TieBreaker = fullTieBreaker;
        hand.HandLabel = $"{FormatFace(groups[0].Face)} High";
    }

    private static int ComputeFullTieBreaker(List<(int Face, int Count)> orderedGroups) {
        int score = 0;
        int limit = Math.Min(orderedGroups.Count, 5);
        for (int i = 0; i < limit; i++) {
            score = score * 20 + Math.Clamp(orderedGroups[i].Face, 0, 19);
        }
        return score;
    }

    private static bool AreAllHandsReady(Dictionary<string, PokerHandState> hands) {
        if (hands.Count == 0) return true;
        foreach (var hand in hands.Values) {
            if (!hand.IsDone) return false;
        }
        return true;
    }

    private static string FormatFace(int face) {
        return face switch {
            1 => "1",
            2 => "2",
            3 => "3",
            4 => "4",
            5 => "5",
            6 => "6",
            _ => face.ToString(CultureInfo.InvariantCulture)
        };
    }

    private static string FormatHand(IReadOnlyList<int> dice) {
        var parts = new string[dice.Count];
        for (int i = 0; i < dice.Count; i++)
            parts[i] = $"{i + 1}:{FormatFace(dice[i])}";
        return string.Join(" ", parts);
    }

    private int DequeueNextRerollIndex(GameSessionContext context, string playerName, int fallbackCount) {
        string key = $"__poker_reroll_{playerName}";
        if (context.Variables.TryGetValue(key, out var obj) && obj is Queue<int> queue && queue.Count > 0)
            return queue.Dequeue();

        return fallbackCount;
    }

    private static void StoreRerollQueue(GameSessionContext context, string playerName, Queue<int> queue) {
        context.Variables[$"__poker_reroll_{playerName}"] = queue;
    }

    private int GetIntParam(
        GameActionConfig action,
        string key,
        int fallback,
        GameSessionContext context,
        IGameActionExecutionService executionService,
        int min,
        int max) {

        if (!action.Parameters.TryGetValue(key, out var raw) || string.IsNullOrWhiteSpace(raw))
            return Math.Clamp(fallback, min, max);

        string formatted = executionService.FormatString(raw, context);
        return int.TryParse(formatted, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
            ? Math.Clamp(parsed, min, max)
            : Math.Clamp(fallback, min, max);
    }

    private static Dictionary<string, PokerHandState> GetOrCreateHands(GameSessionContext context) {
        if (context.Variables.TryGetValue("__poker_hands", out var existing) && existing is Dictionary<string, PokerHandState> map)
            return map;

        var created = new Dictionary<string, PokerHandState>(StringComparer.OrdinalIgnoreCase);
        context.Variables["__poker_hands"] = created;
        return created;
    }
}