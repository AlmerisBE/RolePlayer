namespace RolePlayer.UI.GameDashboard.Windows;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.UI.GameDashboard.Components;
using RolePlayer.UI.GameDashboard.Contracts;
using RolePlayer.UI.Localization.Contracts;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

public class GameDashboardWindow : Window {
    private IGameDashboardPresenter presenter;
    private ILocalizationService localization;

    private DashboardHeaderComponent headerComponent;
    private DashboardFooterComponent footerComponent;
    private DashboardControlComponent controlComponent;
    private DashboardVariablesComponent variablesComponent;
    private DashboardParticipantsComponent participantsComponent;
    private DashboardMessagesComponent messagesComponent;

    public GameDashboardWindow(
        IGameDashboardPresenter presenter,
        ILocalizationService localization,
        DashboardHeaderComponent headerComponent,
        DashboardFooterComponent footerComponent,
        DashboardControlComponent controlComponent,
        DashboardVariablesComponent variablesComponent,
        DashboardParticipantsComponent participantsComponent,
        DashboardMessagesComponent messagesComponent)
        : base("Game Master Dashboard###RolePlayer_GameHost", ImGuiWindowFlags.NoScrollbar) {

        this.presenter = presenter;
        this.localization = localization;

        this.headerComponent = headerComponent;
        this.footerComponent = footerComponent;
        this.controlComponent = controlComponent;
        this.variablesComponent = variablesComponent;
        this.participantsComponent = participantsComponent;
        this.messagesComponent = messagesComponent;

        this.SizeConstraints = new WindowSizeConstraints {
            MinimumSize = new Vector2(700, 500),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
    }

    public override void Draw() {
        var isRunning = this.presenter.CurrentState != SessionState.Inactive;

        // EN-TÊTE
        this.headerComponent.Draw();

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        float footerHeight = ImGui.GetFrameHeight() + ImGui.GetStyle().WindowPadding.Y + ImGui.GetStyle().ItemSpacing.Y * 2;

        if (ImGui.BeginChild("MainDashboardContent", new Vector2(0, -footerHeight), false, ImGuiWindowFlags.NoScrollbar)) {
            if (ImGui.BeginTable("GameHostLayout", 2, ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.Resizable)) {
                ImGui.TableSetupColumn("Configuration", ImGuiTableColumnFlags.WidthStretch, 0.40f);
                ImGui.TableSetupColumn("Session", ImGuiTableColumnFlags.WidthStretch, 0.60f);
                ImGui.TableNextRow();

                // COLONNE GAUCHE (Progression)
                ImGui.TableNextColumn();
                this.controlComponent.Draw();

                // COLONNE DROITE (Détails)
                ImGui.TableNextColumn();

                if (ImGui.BeginChild("SessionDetailsChild", new Vector2(0, 0), false, ImGuiWindowFlags.None)) {
                    if (this.presenter.SelectedGame != null) {
                        ImGui.TextDisabled(this.localization.Translate("host_session_status"));
                        ImGui.Spacing();

                        if (isRunning) {
                            ImGui.TextColored(new Vector4(0.2f, 0.8f, 0.2f, 1.0f), this.presenter.CurrentStageName);

                            string desc = this.presenter.CurrentStageDescription;
                            if (!string.IsNullOrEmpty(desc)) {
                                ImGui.Spacing();
                                ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.7f, 0.7f, 0.7f, 1.0f));
                                ImGui.TextWrapped(desc);
                                ImGui.PopStyleColor();
                            }

                            var timers = this.presenter.RemainingTimers;
                            if (timers != null && timers.Count > 0) {
                                ImGui.Spacing();
                                foreach (var timer in timers) {
                                    string formattedTime = $"{Math.Floor(timer.TotalMinutes):00}:{timer.Seconds:00}";
                                    ImGui.TextColored(new Vector4(1f, 0.6f, 0f, 1f), this.localization.Translate("host_timer_display", formattedTime));
                                }
                            }
                        }
                        else {
                            string stateString = this.localization.Translate($"host_state_{this.presenter.CurrentState.ToString().ToLowerInvariant()}");
                            ImGui.TextColored(new Vector4(0.8f, 0.8f, 0.8f, 1.0f), stateString);
                        }

                        ImGui.Spacing();
                        ImGui.Separator();
                        ImGui.Spacing();

                        this.variablesComponent.Draw();

                        if (isRunning) {
                            this.participantsComponent.Draw();
                            this.DrawBetsAndPayoutsSection();
                            ImGui.Spacing();
                            ImGui.Separator();
                            ImGui.Spacing();
                        }

                        this.messagesComponent.Draw();
                    }
                    else {
                        ImGui.TextDisabled(this.localization.Translate("host_select_game"));
                    }
                }
                ImGui.EndChild();
                ImGui.EndTable();
            }
        }
        ImGui.EndChild();

        ImGui.Separator();
        ImGui.Spacing();

        this.footerComponent.Draw();
    }

    private void DrawBetsAndPayoutsSection() {
        var activeBets = this.presenter.ActiveBets;
        var lastPayouts = this.presenter.LastRoundPayouts;
        bool trackBets = this.presenter.SelectedGame?.Parameters.TryGetValue("TrackBets", out var tb) == true &&
                         tb.Equals("true", StringComparison.OrdinalIgnoreCase);

        if (!trackBets && activeBets.Count == 0 && lastPayouts.Count == 0) return;

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextUnformatted(this.localization.Translate("host_bets_header", this.presenter.TotalBetPool.ToString("N0", CultureInfo.InvariantCulture)));
        ImGui.Spacing();

        if (activeBets.Count == 0) {
            ImGui.TextDisabled(this.localization.Translate("host_no_active_bets"));
        }
        else if (ImGui.BeginTable("ActiveBetsTable", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit)) {
            ImGui.TableSetupColumn(this.localization.Translate("host_col_player"), ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn(this.localization.Translate("host_bet_target"), ImGuiTableColumnFlags.WidthFixed, 90f);
            ImGui.TableSetupColumn(this.localization.Translate("host_bet_amount"), ImGuiTableColumnFlags.WidthFixed, 95f);
            ImGui.TableHeadersRow();

            for (int i = 0; i < activeBets.Count; i++) {
                var bet = activeBets[i];
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                ImGui.TextUnformatted(bet.PlayerName);

                ImGui.TableNextColumn();
                ImGui.TextUnformatted(bet.TargetOption);

                ImGui.TableNextColumn();
                ImGui.Text($"{bet.Amount.ToString("N0", CultureInfo.InvariantCulture)}g");
            }

            ImGui.EndTable();
        }

        if (lastPayouts.Count > 0) {
            ImGui.Spacing();
            ImGui.TextDisabled(this.localization.Translate("host_last_payouts_header"));

            if (ImGui.BeginTable("LastPayoutsTable", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit)) {
                ImGui.TableSetupColumn(this.localization.Translate("host_col_player"), ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn(this.localization.Translate("host_payout_outcome"), ImGuiTableColumnFlags.WidthFixed, 100f);
                ImGui.TableSetupColumn(this.localization.Translate("host_payout_amount"), ImGuiTableColumnFlags.WidthFixed, 135f);
                ImGui.TableHeadersRow();

                for (int i = 0; i < lastPayouts.Count; i++) {
                    var record = lastPayouts[i];
                    ImGui.TableNextRow();

                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(record.PlayerName);

                    ImGui.TableNextColumn();
                    ImGui.TextUnformatted(record.OutcomeLabel);

                    ImGui.TableNextColumn();
                    if (record.TotalPayout > 0) {
                        string formattedPay = $"{record.TotalPayout.ToString("N0", CultureInfo.InvariantCulture)}g";
                        string netText = record.NetProfit >= 0
                            ? $"+{record.NetProfit.ToString("N0", CultureInfo.InvariantCulture)}g"
                            : $"{record.NetProfit.ToString("N0", CultureInfo.InvariantCulture)}g";
                        var color = record.NetProfit >= 0
                            ? new Vector4(0.30f, 0.90f, 0.42f, 1.0f)
                            : new Vector4(0.95f, 0.72f, 0.25f, 1.0f);
                        ImGui.TextColored(color, $"{formattedPay} ({netText})");
                    }
                    else if (record.NetProfit < 0) {
                        ImGui.TextColored(new Vector4(0.95f, 0.35f, 0.35f, 1.0f), $"{record.NetProfit.ToString("N0", CultureInfo.InvariantCulture)}g");
                    }
                    else {
                        ImGui.TextDisabled("0g");
                    }
                }

                ImGui.EndTable();
            }
        }

        this.DrawSessionLedgerSection();
    }

    private void DrawSessionLedgerSection() {
        var vars = this.presenter.ActiveVariables;
        bool isSlotsLedger = vars.ContainsKey("__slots_player_ledger") ||
                             vars.ContainsKey("slots_session_house_bank") ||
                             vars.ContainsKey("slots_house_bank");
        bool isDerbyLedger = !isSlotsLedger && (
                             vars.ContainsKey("__derby_player_ledger") ||
                             vars.ContainsKey("derby_session_house_bank") ||
                             vars.ContainsKey("derby_house_bank"));

        if (!isSlotsLedger && !isDerbyLedger) return;

        string ledgerKey = isSlotsLedger ? "__slots_player_ledger" : "__derby_player_ledger";
        string sessionBankKey = isSlotsLedger ? "slots_session_house_bank" : "derby_session_house_bank";
        string totalBankKey = isSlotsLedger ? "slots_house_bank" : "derby_house_bank";
        string jackpotKey = isSlotsLedger ? "jackpot" : "derby_jackpot";

        bool hasLedgerVar = vars.TryGetValue(ledgerKey, out var ledgerObj) && ledgerObj is Dictionary<string, long>;
        var ledger = hasLedgerVar ? (Dictionary<string, long>)ledgerObj! : null;
        long sessionBank = ReadVarLong(vars, sessionBankKey);
        long totalBank = ReadVarLong(vars, totalBankKey);
        long jackpot = ReadVarLong(vars, jackpotKey);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        ImGui.TextUnformatted(this.localization.Translate("host_ledger_header"));
        ImGui.TextColored(
            new Vector4(0.95f, 0.80f, 0.35f, 1.0f),
            this.localization.Translate(
                "host_ledger_bank_summary",
                FormatSignedLong(sessionBank),
                FormatSignedLong(totalBank),
                jackpot.ToString("N0", CultureInfo.InvariantCulture)));
        ImGui.Spacing();

        if (ledger == null || ledger.Count == 0) {
            ImGui.TextDisabled(this.localization.Translate("host_ledger_empty"));
            return;
        }

        string? playerToSettle = null;
        var orderedEntries = ledger
            .OrderByDescending(kvp => kvp.Value != 0)
            .ThenByDescending(kvp => kvp.Value)
            .ThenBy(kvp => kvp.Key, StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (ImGui.BeginTable("SessionLedgerTable", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit)) {
            ImGui.TableSetupColumn(this.localization.Translate("host_col_player"), ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn(this.localization.Translate("host_ledger_balance"), ImGuiTableColumnFlags.WidthFixed, 165f);
            ImGui.TableSetupColumn(this.localization.Translate("config_common_actions"), ImGuiTableColumnFlags.WidthFixed, 34f);
            ImGui.TableHeadersRow();

            for (int i = 0; i < orderedEntries.Count; i++) {
                var entry = orderedEntries[i];
                ImGui.TableNextRow();

                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(entry.Key);

                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                if (entry.Value > 0) {
                    ImGui.TextColored(
                        new Vector4(0.30f, 0.90f, 0.42f, 1.0f),
                        this.localization.Translate("host_ledger_bank_pays", entry.Value.ToString("N0", CultureInfo.InvariantCulture)));
                }
                else if (entry.Value < 0) {
                    ImGui.TextColored(
                        new Vector4(0.95f, 0.35f, 0.35f, 1.0f),
                        this.localization.Translate("host_ledger_player_owes", Math.Abs(entry.Value).ToString("N0", CultureInfo.InvariantCulture)));
                }
                else {
                    ImGui.TextDisabled("0g");
                }

                ImGui.TableNextColumn();
                bool isSettled = entry.Value == 0;
                if (isSettled) ImGui.BeginDisabled();
                ImGui.PushFont(UiBuilder.IconFont);
                if (ImGui.Button($"{FontAwesomeIcon.Check.ToIconString()}##SettleLedger_{i}")) {
                    playerToSettle = entry.Key;
                }
                ImGui.PopFont();
                if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) {
                    ImGui.SetTooltip(this.localization.Translate("host_ledger_settle_tooltip"));
                }
                if (isSettled) ImGui.EndDisabled();
            }

            ImGui.EndTable();
        }

        if (playerToSettle != null) {
            ledger[playerToSettle] = 0L;
        }

        ImGui.Spacing();
        if (ImGui.Button(this.localization.Translate("host_ledger_reset_all"))) {
            ledger.Clear();
            this.presenter.SetVariable(sessionBankKey, 0L);
        }
    }

    private static string FormatSignedLong(long value) {
        if (value > 0) return $"+{value.ToString("N0", CultureInfo.InvariantCulture)}";
        if (value < 0) return $"-{Math.Abs(value).ToString("N0", CultureInfo.InvariantCulture)}";
        return "0";
    }

    private static long ReadVarLong(IReadOnlyDictionary<string, object> vars, string key) {
        if (!vars.TryGetValue(key, out var val) || val == null) return 0L;
        if (val is long l) return l;
        if (val is int i) return i;
        return long.TryParse(Convert.ToString(val, CultureInfo.InvariantCulture), NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)
            ? parsed
            : 0L;
    }

    public void OpenForGame() {
        this.IsOpen = true;
        ImGui.SetWindowFocus();
    }
}