namespace RolePlayer.Core.GameEngine.Services.Handlers;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

public class ResolveDartsHandler : IGameActionHandler {
    private const string StateKey = "__darts_state";
    private readonly IBetAmountParser amountParser;

    public string ActionType => "ResolveDarts";

    public ResolveDartsHandler(IBetAmountParser amountParser) {
        this.amountParser = amountParser;
    }

    private sealed class DartsPlayerState {
        public int Score { get; set; }
        public int TurnStartScore { get; set; }
        public int LegsWon { get; set; }
        public int DartsThrown { get; set; }
        public int ValidPointsScored { get; set; }
        public int Busts { get; set; }
        public DartTarget? PendingAim { get; set; }
    }

    private sealed class DartsMatchState {
        public Dictionary<string, DartsPlayerState> Players { get; } = new(StringComparer.OrdinalIgnoreCase);
        public int CurrentPlayerIndex { get; set; }
        public int LegStarterIndex { get; set; }
        public int CurrentLegNumber { get; set; } = 1;
        public int DartInTurn { get; set; } = 1;
        public int TurnPointsScored { get; set; }
        public string WinnerName { get; set; } = string.Empty;
        public string WinningImpactCode { get; set; } = string.Empty;
        public int WinningImpactPoints { get; set; }
        public bool IsSettled { get; set; }
    }

    public void Execute(GameActionConfig action, GameSessionContext context, IGameActionExecutionService executionService) {
        string mode = action.Parameters.TryGetValue("Mode", out var m) && !string.IsNullOrWhiteSpace(m)
            ? m.Trim()
            : "ThrowDart";

        string prefix = action.Parameters.TryGetValue("ResultPrefix", out var pfx) && !string.IsNullOrWhiteSpace(pfx)
            ? pfx.Trim()
            : "[Darts]";

        var state = GetOrCreateState(context);

        if (mode.Equals("InitMatch", StringComparison.OrdinalIgnoreCase)) {
            this.ExecuteInitMatch(prefix, state, context, executionService);
            return;
        }

        if (mode.Equals("RegisterPlayer", StringComparison.OrdinalIgnoreCase)) {
            this.ExecuteRegisterPlayer(prefix, state, context, executionService);
            return;
        }

        if (mode.Equals("UnregisterPlayer", StringComparison.OrdinalIgnoreCase)) {
            this.ExecuteUnregisterPlayer(prefix, state, context, executionService);
            return;
        }

        if (mode.Equals("StartLeg", StringComparison.OrdinalIgnoreCase)) {
            this.ExecuteStartLeg(prefix, state, context, executionService, resetMatch: true);
            return;
        }

        if (mode.Equals("SetAim", StringComparison.OrdinalIgnoreCase)) {
            this.ExecuteSetAim(prefix, state, context, executionService);
            return;
        }

        if (mode.Equals("BroadcastStandings", StringComparison.OrdinalIgnoreCase)) {
            this.BroadcastStandings(prefix, state, context, executionService);
            return;
        }

        if (mode.Equals("SettleMatch", StringComparison.OrdinalIgnoreCase)) {
            this.ExecuteSettleMatch(prefix, state, context, executionService);
            return;
        }

        this.ExecuteThrowDart(prefix, state, context, executionService);
    }

    private void ExecuteInitMatch(
        string prefix,
        DartsMatchState state,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        state.Players.Clear();
        state.CurrentPlayerIndex = 0;
        state.LegStarterIndex = 0;
        state.CurrentLegNumber = 1;
        state.DartInTurn = 1;
        state.TurnPointsScored = 0;
        state.WinnerName = string.Empty;
        state.WinningImpactCode = string.Empty;
        state.WinningImpactPoints = 0;
        state.IsSettled = false;

        context.Variables["darts_winner"] = string.Empty;
        context.Variables["darts_current_player"] = string.Empty;
        context.Variables["darts_match_finished"] = false;

        int startingScore = ReadStartingScore(context);
        bool doubleOut = ReadDoubleOut(context);
        int legsToWin = ReadLegsToWin(context);
        long entryFee = ReadEntryFee(context);
        int commissionPercent = ReadCommissionPercent(context);

        var lang = context.MessageLanguage;
        string modeLabel = GameMessageCatalog.Format(lang, doubleOut ? "darts_mode_double" : "darts_mode_straight");

        string msg = entryFee > 0
            ? GameMessageCatalog.Format(lang, "darts_registration_open_buyin",
                prefix, startingScore, modeLabel, legsToWin, this.amountParser.Format(entryFee), commissionPercent)
            : GameMessageCatalog.Format(lang, "darts_registration_open_free",
                prefix, startingScore, modeLabel, legsToWin);

        executionService.RequestBroadcast(msg);
    }

    private void ExecuteRegisterPlayer(
        string prefix,
        DartsMatchState state,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        string sender = context.CurrentEvent?.Sender?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(sender)) return;

        var lang = context.MessageLanguage;

        bool alreadyIn = context.Participants.Any(p => p.Equals(sender, StringComparison.OrdinalIgnoreCase));
        if (alreadyIn) {
            executionService.RequestBroadcast(
                GameMessageCatalog.Format(lang, "darts_already_registered", prefix),
                MessageAudience.PrivateToSender,
                sender,
                context.CurrentEvent is ChatGameEvent chatEvt ? chatEvt.Channel : null);
            return;
        }

        context.Participants.Add(sender);
        executionService.RequestParticipantsChange();

        long entryFee = ReadEntryFee(context);
        if (entryFee > 0) {
            this.EnsurePlayerBuyInBet(context, sender, entryFee);
            executionService.RequestBetsChange();

            int count = context.Participants.Count;
            long grossPot = count * entryFee;
            int commissionPercent = ReadCommissionPercent(context);
            long commission = count >= 2 ? (grossPot * commissionPercent) / 100L : 0L;
            long prize = grossPot - commission;

            executionService.RequestBroadcast(GameMessageCatalog.Format(
                lang,
                "darts_registered_buyin",
                prefix,
                sender,
                this.amountParser.Format(entryFee),
                count,
                this.amountParser.Format(grossPot),
                this.amountParser.Format(prize)));
        }
        else {
            executionService.RequestBroadcast(GameMessageCatalog.Format(
                lang,
                "darts_registered_free",
                prefix,
                sender,
                context.Participants.Count));
        }
    }

    private void ExecuteUnregisterPlayer(
        string prefix,
        DartsMatchState state,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        string sender = context.CurrentEvent?.Sender?.Trim() ?? string.Empty;
        if (string.IsNullOrWhiteSpace(sender)) return;

        int index = context.Participants.FindIndex(p => p.Equals(sender, StringComparison.OrdinalIgnoreCase));
        if (index < 0) return;

        context.Participants.RemoveAt(index);
        state.Players.Remove(sender);
        bool removedBet = context.ActiveBets.RemoveAll(b => b.PlayerName.Equals(sender, StringComparison.OrdinalIgnoreCase)) > 0;

        executionService.RequestParticipantsChange();
        if (removedBet) executionService.RequestBetsChange();

        executionService.RequestBroadcast(GameMessageCatalog.Format(
            context.MessageLanguage,
            "darts_unregistered",
            prefix,
            sender));
    }

    private void ExecuteStartLeg(
        string prefix,
        DartsMatchState state,
        GameSessionContext context,
        IGameActionExecutionService executionService,
        bool resetMatch) {

        if (context.Participants.Count == 0) return;

        int startingScore = ReadStartingScore(context);
        long entryFee = ReadEntryFee(context);

        if (resetMatch) {
            state.Players.Clear();
            state.CurrentLegNumber = 1;
            state.LegStarterIndex = 0;
            state.WinnerName = string.Empty;
            state.WinningImpactCode = string.Empty;
            state.WinningImpactPoints = 0;
            state.IsSettled = false;

            context.Variables["darts_winner"] = string.Empty;
            context.Variables["darts_match_finished"] = false;
            context.LastRoundPayouts.Clear();

            // Ensure every participant (including host-added participants or rematches) has an entry-fee bet when entry_fee > 0
            if (entryFee > 0) {
                bool betsModified = false;
                for (int i = 0; i < context.Participants.Count; i++) {
                    if (this.EnsurePlayerBuyInBet(context, context.Participants[i], entryFee)) {
                        betsModified = true;
                    }
                }
                if (betsModified) executionService.RequestBetsChange();
            }
        }

        for (int i = 0; i < context.Participants.Count; i++) {
            string player = context.Participants[i];
            if (!state.Players.TryGetValue(player, out var ps)) {
                ps = new DartsPlayerState();
                state.Players[player] = ps;
            }

            ps.Score = startingScore;
            ps.TurnStartScore = startingScore;
            ps.PendingAim = null;
            if (resetMatch) {
                ps.LegsWon = 0;
                ps.DartsThrown = 0;
                ps.ValidPointsScored = 0;
                ps.Busts = 0;
            }
            context.Variables[$"Score_{player}"] = startingScore;
        }

        state.CurrentPlayerIndex = state.LegStarterIndex % context.Participants.Count;
        state.DartInTurn = 1;
        state.TurnPointsScored = 0;

        this.AnnounceCurrentTurn(prefix, state, context, executionService);
    }

    private void ExecuteSetAim(
        string prefix,
        DartsMatchState state,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        if (context.Participants.Count == 0 || context.CurrentEvent is not ChatGameEvent chat) return;

        string sender = chat.Sender.Trim();
        string activePlayer = context.Participants[state.CurrentPlayerIndex % context.Participants.Count];
        var lang = context.MessageLanguage;

        if (!sender.Equals(activePlayer, StringComparison.OrdinalIgnoreCase)) {
            executionService.RequestBroadcast(
                GameMessageCatalog.Format(lang, "darts_not_your_turn", prefix, activePlayer),
                MessageAudience.PrivateToSender,
                sender,
                chat.Channel);
            return;
        }

        var ps = this.GetOrInitPlayerState(state, activePlayer, context);
        bool doubleOut = ReadDoubleOut(context);

        if (!DartsBoard.TryParseTarget(chat.RawArguments, out var parsedTarget, out bool isAuto)) {
            executionService.RequestBroadcast(
                GameMessageCatalog.Format(lang, "darts_aim_invalid", prefix),
                MessageAudience.PrivateToSender,
                sender,
                chat.Channel);
            return;
        }

        if (isAuto) {
            ps.PendingAim = null;
            var autoTarget = DartsBoard.ComputeAutoAim(ps.Score, doubleOut);
            executionService.RequestBroadcast(
                GameMessageCatalog.Format(lang, "darts_aim_auto", prefix, autoTarget.Code),
                MessageAudience.PrivateToSender,
                sender,
                chat.Channel);
            return;
        }

        ps.PendingAim = parsedTarget;
        executionService.RequestBroadcast(
            GameMessageCatalog.Format(lang, "darts_aim_confirmed", prefix, parsedTarget.Code),
            MessageAudience.PrivateToSender,
            sender,
            chat.Channel);
    }

    private void ExecuteThrowDart(
        string prefix,
        DartsMatchState state,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        if (context.Participants.Count == 0 || context.CurrentEvent is not DiceRollGameEvent dice) return;
        if (!string.IsNullOrEmpty(state.WinnerName)) return;

        string sender = dice.Sender.Trim();
        string activePlayer = context.Participants[state.CurrentPlayerIndex % context.Participants.Count];
        if (!sender.Equals(activePlayer, StringComparison.OrdinalIgnoreCase)) return;

        var ps = this.GetOrInitPlayerState(state, activePlayer, context);
        bool doubleOut = ReadDoubleOut(context);
        int dartsPerTurn = ReadDartsPerTurn(context);
        int legsToWin = ReadLegsToWin(context);
        var lang = context.MessageLanguage;

        var aimed = ps.PendingAim ?? DartsBoard.ComputeAutoAim(ps.Score, doubleOut);
        ps.PendingAim = null; // Reset to auto after each dart to prevent accidental busts

        var impact = DartsBoard.ResolveThrow(aimed, dice.Roll);
        var evaluation = DartsBoard.EvaluateScore(ps.Score, ps.TurnStartScore, impact, doubleOut);

        ps.DartsThrown++;

        if (evaluation.Kind == DartThrowOutcomeKind.LegWon) {
            ps.ValidPointsScored += impact.Points;
            ps.Score = 0;
            ps.LegsWon++;
            context.Variables[$"Score_{activePlayer}"] = 0;

            if (ps.LegsWon >= legsToWin) {
                state.WinnerName = activePlayer;
                state.WinningImpactCode = impact.Code;
                state.WinningImpactPoints = impact.Points;
                context.Variables["darts_winner"] = activePlayer;
                context.Variables["darts_match_finished"] = true;

                executionService.RequestStageAdvance();
                return;
            }

            executionService.RequestBroadcast(GameMessageCatalog.Format(
                lang,
                "darts_leg_won",
                prefix,
                activePlayer,
                impact.Code,
                impact.Points,
                state.CurrentLegNumber,
                ps.LegsWon,
                legsToWin));

            state.CurrentLegNumber++;
            state.LegStarterIndex = (state.LegStarterIndex + 1) % context.Participants.Count;
            this.ExecuteStartLeg(prefix, state, context, executionService, resetMatch: false);
            return;
        }

        if (evaluation.Kind == DartThrowOutcomeKind.Bust) {
            // Undo any points accumulated during this visit from ValidPointsScored
            ps.ValidPointsScored = Math.Max(0, ps.ValidPointsScored - state.TurnPointsScored);
            ps.Score = evaluation.NewScore;
            ps.Busts++;
            context.Variables[$"Score_{activePlayer}"] = ps.Score;

            executionService.RequestBroadcast(GameMessageCatalog.Format(
                lang,
                "darts_throw_bust",
                prefix,
                activePlayer,
                state.DartInTurn,
                dartsPerTurn,
                aimed.ShortCode,
                dice.Roll,
                impact.Code,
                impact.Points,
                ps.Score));

            this.AdvanceToNextPlayer(prefix, state, context, executionService);
            return;
        }

        // Standard Hit
        ps.Score = evaluation.NewScore;
        ps.ValidPointsScored += impact.Points;
        state.TurnPointsScored += impact.Points;
        context.Variables[$"Score_{activePlayer}"] = ps.Score;

        executionService.RequestBroadcast(GameMessageCatalog.Format(
            lang,
            "darts_throw_hit",
            prefix,
            activePlayer,
            state.DartInTurn,
            dartsPerTurn,
            aimed.ShortCode,
            dice.Roll,
            impact.Code,
            impact.Points,
            ps.Score));

        if (state.DartInTurn >= dartsPerTurn) {
            executionService.RequestBroadcast(GameMessageCatalog.Format(
                lang,
                "darts_turn_end",
                prefix,
                activePlayer,
                state.TurnPointsScored,
                ps.Score));

            this.AdvanceToNextPlayer(prefix, state, context, executionService);
        }
        else {
            state.DartInTurn++;
        }
    }

    private void ExecuteSettleMatch(
        string prefix,
        DartsMatchState state,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        if (state.IsSettled) return;
        state.IsSettled = true;

        var lang = context.MessageLanguage;
        string winner = state.WinnerName;

        // If host manually ended the match before anyone hit 0, pick the leading player (most legs, then lowest remaining score)
        if (string.IsNullOrWhiteSpace(winner) && context.Participants.Count > 0) {
            winner = context.Participants
                .OrderByDescending(p => state.Players.TryGetValue(p, out var ps) ? ps.LegsWon : 0)
                .ThenBy(p => state.Players.TryGetValue(p, out var ps) ? ps.Score : int.MaxValue)
                .First();
            state.WinnerName = winner;
            context.Variables["darts_winner"] = winner;
        }

        if (!string.IsNullOrWhiteSpace(winner) && state.Players.TryGetValue(winner, out var winnerState)) {
            double threeDartAvg = winnerState.DartsThrown > 0
                ? (winnerState.ValidPointsScored * 3.0) / winnerState.DartsThrown
                : 0.0;
            string avgFormatted = threeDartAvg.ToString("F1", CultureInfo.InvariantCulture);

            string impactCode = string.IsNullOrWhiteSpace(state.WinningImpactCode) ? "-" : state.WinningImpactCode;
            executionService.RequestBroadcast(GameMessageCatalog.Format(
                lang,
                "darts_match_won",
                prefix,
                winner,
                impactCode,
                state.WinningImpactPoints,
                winnerState.DartsThrown,
                avgFormatted));
        }

        this.BroadcastStandings(prefix, state, context, executionService);

        long entryFee = ReadEntryFee(context);
        if (entryFee > 0 && context.Participants.Count >= 2 && !string.IsNullOrWhiteSpace(winner)) {
            int count = context.Participants.Count;
            long grossPot = count * entryFee;
            int commissionPercent = ReadCommissionPercent(context);
            long commission = (grossPot * commissionPercent) / 100L;
            long winnerPrize = grossPot - commission;

            var payouts = new List<PayoutRecord>(count);
            for (int i = 0; i < count; i++) {
                string player = context.Participants[i];
                bool isWinner = player.Equals(winner, StringComparison.OrdinalIgnoreCase);
                payouts.Add(new PayoutRecord {
                    PlayerName = player,
                    StakeAmount = entryFee,
                    TotalPayout = isWinner ? winnerPrize : 0L,
                    OutcomeLabel = isWinner ? "Winner" : "Entry Fee"
                });
            }

            context.LastRoundPayouts.Clear();
            context.LastRoundPayouts.AddRange(payouts);
            executionService.RequestPayoutsRecorded(payouts, commission);
            executionService.RequestBetsChange();

            executionService.RequestBroadcast(GameMessageCatalog.Format(
                lang,
                "darts_payout_summary",
                prefix,
                this.amountParser.Format(grossPot),
                commissionPercent,
                this.amountParser.Format(commission),
                winner,
                this.amountParser.Format(winnerPrize),
                this.amountParser.Format(Math.Max(0L, winnerPrize - entryFee))));
        }
    }

    private void AdvanceToNextPlayer(
        string prefix,
        DartsMatchState state,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        if (context.Participants.Count == 0) return;

        state.CurrentPlayerIndex = (state.CurrentPlayerIndex + 1) % context.Participants.Count;
        state.DartInTurn = 1;
        state.TurnPointsScored = 0;

        this.AnnounceCurrentTurn(prefix, state, context, executionService);
    }

    private void AnnounceCurrentTurn(
        string prefix,
        DartsMatchState state,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        string activePlayer = context.Participants[state.CurrentPlayerIndex % context.Participants.Count];
        var ps = this.GetOrInitPlayerState(state, activePlayer, context);
        ps.TurnStartScore = ps.Score;
        ps.PendingAim = null;

        context.Variables["darts_current_player"] = activePlayer;

        bool doubleOut = ReadDoubleOut(context);
        var autoTarget = DartsBoard.ComputeAutoAim(ps.Score, doubleOut);

        executionService.RequestBroadcast(GameMessageCatalog.Format(
            context.MessageLanguage,
            "darts_turn_start",
            prefix,
            activePlayer,
            ps.Score,
            autoTarget.Code));
    }

    private void BroadcastStandings(
        string prefix,
        DartsMatchState state,
        GameSessionContext context,
        IGameActionExecutionService executionService) {

        if (context.Participants.Count == 0) return;

        int legsToWin = ReadLegsToWin(context);
        var ordered = context.Participants
            .Select(p => (Name: p, State: this.GetOrInitPlayerState(state, p, context)))
            .OrderByDescending(x => x.State.LegsWon)
            .ThenBy(x => x.State.Score)
            .ToList();

        var parts = new List<string>(ordered.Count);
        for (int i = 0; i < ordered.Count; i++) {
            var item = ordered[i];
            string entry = legsToWin > 1
                ? $"{i + 1}. {item.Name} ({item.State.LegsWon}L / {item.State.Score} pts)"
                : $"{i + 1}. {item.Name} ({item.State.Score} pts)";
            parts.Add(entry);
        }

        executionService.RequestBroadcast(GameMessageCatalog.Format(
            context.MessageLanguage,
            "darts_standings",
            prefix,
            string.Join(" | ", parts)));
    }

    private bool EnsurePlayerBuyInBet(GameSessionContext context, string playerName, long entryFee) {
        for (int i = 0; i < context.ActiveBets.Count; i++) {
            if (context.ActiveBets[i].PlayerName.Equals(playerName, StringComparison.OrdinalIgnoreCase)) {
                context.ActiveBets[i].Amount = entryFee;
                return false;
            }
        }

        context.ActiveBets.Add(new PlayerBet {
            PlayerName = playerName,
            Amount = entryFee,
            TargetOption = "Tournament Entry"
        });
        return true;
    }

    private DartsPlayerState GetOrInitPlayerState(DartsMatchState state, string playerName, GameSessionContext context) {
        if (!state.Players.TryGetValue(playerName, out var ps)) {
            int starting = ReadStartingScore(context);
            ps = new DartsPlayerState { Score = starting, TurnStartScore = starting };
            state.Players[playerName] = ps;
        }
        return ps;
    }

    private static DartsMatchState GetOrCreateState(GameSessionContext context) {
        if (context.Variables.TryGetValue(StateKey, out var obj) && obj is DartsMatchState existing) {
            return existing;
        }

        var created = new DartsMatchState();
        context.Variables[StateKey] = created;
        return created;
    }

    private static int ReadStartingScore(GameSessionContext context) =>
        Math.Max(1, ReadVarInt(context, "starting_score", 501));

    private static bool ReadDoubleOut(GameSessionContext context) =>
        ReadVarBool(context, "double_out", false);

    private static int ReadLegsToWin(GameSessionContext context) =>
        Math.Max(1, ReadVarInt(context, "legs_to_win", 1));

    private static int ReadDartsPerTurn(GameSessionContext context) =>
        Math.Clamp(ReadVarInt(context, "darts_per_turn", 3), 1, 9);

    private static long ReadEntryFee(GameSessionContext context) =>
        Math.Max(0L, ReadVarLong(context, "entry_fee", 0L));

    private static int ReadCommissionPercent(GameSessionContext context) =>
        Math.Clamp(ReadVarInt(context, "commission_percent", 10), 0, 50);

    private static int ReadVarInt(GameSessionContext context, string key, int fallback) {
        if (!context.Variables.TryGetValue(key, out var val) || val == null) return fallback;
        if (val is int i) return i;
        if (val is long l) return (int)l;
        return int.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed)
            ? parsed
            : fallback;
    }

    private static long ReadVarLong(GameSessionContext context, string key, long fallback) {
        if (!context.Variables.TryGetValue(key, out var val) || val == null) return fallback;
        if (val is long l) return l;
        if (val is int i) return i;
        return long.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)
            ? parsed
            : fallback;
    }

    private static bool ReadVarBool(GameSessionContext context, string key, bool fallback) {
        if (!context.Variables.TryGetValue(key, out var val) || val == null) return fallback;
        if (val is bool b) return b;
        return bool.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), out bool parsed) ? parsed : fallback;
    }
}
