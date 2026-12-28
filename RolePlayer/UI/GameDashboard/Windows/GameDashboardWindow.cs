namespace RolePlayer.UI.GameDashboard.Windows;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.UI.Common.Contracts;
using RolePlayer.UI.GameDashboard.Components;
using RolePlayer.UI.GameDashboard.Contracts;
using RolePlayer.UI.Localization.Contracts;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

public class GameDashboardWindow : Window {
    private const string TabSession = "session";
    private const string TabCashbox = "cashbox";
    private const string TabConfig = "config";
    private const string TabMessages = "messages";

    private static readonly Vector4 ColorGreen = new(0.28f, 0.88f, 0.42f, 1.0f);
    private static readonly Vector4 ColorRed = new(0.95f, 0.35f, 0.35f, 1.0f);
    private static readonly Vector4 ColorGold = new(0.95f, 0.78f, 0.25f, 1.0f);
    private static readonly Vector4 ColorMuted = new(0.68f, 0.68f, 0.68f, 1.0f);

    private readonly IGameDashboardPresenter presenter;
    private readonly ILocalizationService localization;
    private readonly ISidebarNavigationComponent sidebarNavigation;

    private readonly DashboardHeaderComponent headerComponent;
    private readonly DashboardControlComponent controlComponent;
    private readonly DashboardVariablesComponent variablesComponent;
    private readonly DashboardParticipantsComponent participantsComponent;
    private readonly DashboardMessagesComponent messagesComponent;

    private string selectedTab = TabConfig;
    private SessionState lastObservedState = SessionState.Inactive;

    public GameDashboardWindow(
        IGameDashboardPresenter presenter,
        ILocalizationService localization,
        ISidebarNavigationComponent sidebarNavigation,
        DashboardHeaderComponent headerComponent,
        DashboardControlComponent controlComponent,
        DashboardVariablesComponent variablesComponent,
        DashboardParticipantsComponent participantsComponent,
        DashboardMessagesComponent messagesComponent)
        : base("Game Master Dashboard###RolePlayer_GameHost", ImGuiWindowFlags.NoScrollbar) {

        this.presenter = presenter;
        this.localization = localization;
        this.sidebarNavigation = sidebarNavigation;

        this.headerComponent = headerComponent;
        this.controlComponent = controlComponent;
        this.variablesComponent = variablesComponent;
        this.participantsComponent = participantsComponent;
        this.messagesComponent = messagesComponent;

        this.SizeConstraints = new WindowSizeConstraints {
            MinimumSize = new Vector2(760, 520),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
    }

    public override void Draw() {
        var currentState = this.presenter.CurrentState;
        var isRunning = currentState != SessionState.Inactive;

        // Auto-switch to Session tab when a session starts
        if (this.lastObservedState == SessionState.Inactive && isRunning) {
            this.selectedTab = TabSession;
        }
        this.lastObservedState = currentState;

        bool hasLedger = this.HasSessionLedger(out int unsettledLedgerCount);
        if (this.selectedTab == TabCashbox && !hasLedger) {
            this.selectedTab = isRunning ? TabSession : TabConfig;
        }
        if (this.selectedTab == TabMessages && this.presenter.SelectedGame == null) {
            this.selectedTab = TabConfig;
        }

        // Compact 1-line top bar
        this.headerComponent.Draw(() => this.selectedTab = TabConfig);

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        if (ImGui.BeginTable("GameHostShellLayout", 2, ImGuiTableFlags.None)) {
            ImGui.TableSetupColumn("Sidebar", ImGuiTableColumnFlags.WidthFixed, 162f);
            ImGui.TableSetupColumn("Content", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            this.DrawSidebar(isRunning, hasLedger, unsettledLedgerCount);

            ImGui.TableNextColumn();
            this.DrawActiveTabContent(isRunning, hasLedger);

            ImGui.EndTable();
        }
    }

    private void DrawSidebar(bool isRunning, bool hasLedger, int unsettledLedgerCount) {
        string? sessionBadge = isRunning && this.presenter.Participants.Count > 0
            ? this.presenter.Participants.Count.ToString(CultureInfo.InvariantCulture)
            : null;

        string? cashboxBadge = unsettledLedgerCount > 0
            ? unsettledLedgerCount.ToString(CultureInfo.InvariantCulture)
            : null;

        bool configIncomplete = this.presenter.SelectedGame == null || this.presenter.SelectedChannels.Count == 0;
        string? configBadge = configIncomplete ? "!" : null;

        var items = new List<SidebarNavItem> {
            new(TabSession, this.localization.Translate("host_nav_session"), FontAwesomeIcon.Play, sessionBadge, ColorGreen),
            new(TabCashbox, this.localization.Translate("host_nav_cashbox"), FontAwesomeIcon.Coins, cashboxBadge, ColorGold, Visible: hasLedger),
            new(TabConfig, this.localization.Translate("host_nav_config"), FontAwesomeIcon.Cog, configBadge, ColorRed),
            new(TabMessages, this.localization.Translate("host_nav_messages"), FontAwesomeIcon.Comment, Visible: this.presenter.SelectedGame != null)
        };

        this.selectedTab = this.sidebarNavigation.Draw("GameHostSidebarNav", items, this.selectedTab, 156f);
    }

    private void DrawActiveTabContent(bool isRunning, bool hasLedger) {
        switch (this.selectedTab) {
            case TabCashbox when hasLedger:
                this.DrawCashboxTab();
                break;
            case TabConfig:
                this.DrawConfigurationTab(isRunning);
                break;
            case TabMessages:
                this.DrawMessagesTab();
                break;
            default:
                this.DrawSessionTab(isRunning);
                break;
        }
    }

    private void DrawSessionTab(bool isRunning) {
        if (this.presenter.SelectedGame == null) {
            DrawWrappedText(ColorMuted, this.localization.Translate("host_select_game"));
            ImGui.Spacing();
            if (ImGui.Button(this.localization.Translate("host_open_config_button"))) {
                this.selectedTab = TabConfig;
            }
            return;
        }

        if (ImGui.BeginTable("GameHostSessionSplit", 2, ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.Resizable)) {
            ImGui.TableSetupColumn("Stages", ImGuiTableColumnFlags.WidthStretch, 0.38f);
            ImGui.TableSetupColumn("LiveDetails", ImGuiTableColumnFlags.WidthStretch, 0.62f);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            this.controlComponent.Draw();

            ImGui.TableNextColumn();
            if (ImGui.BeginChild("SessionDetailsChild", new Vector2(0, 0), false, ImGuiWindowFlags.None)) {
                ImGui.TextDisabled(this.localization.Translate("host_session_status"));
                ImGui.Spacing();

                if (isRunning) {
                    DrawWrappedText(new Vector4(0.2f, 0.8f, 0.2f, 1.0f), this.presenter.CurrentStageName);

                    string desc = this.presenter.CurrentStageDescription;
                    if (!string.IsNullOrEmpty(desc)) {
                        ImGui.Spacing();
                        DrawWrappedText(new Vector4(0.7f, 0.7f, 0.7f, 1.0f), desc);
                    }

                    var timers = this.presenter.RemainingTimers;
                    if (timers != null && timers.Count > 0) {
                        ImGui.Spacing();
                        foreach (var timer in timers) {
                            string formattedTime = $"{Math.Floor(timer.TotalMinutes):00}:{timer.Seconds:00}";
                            ImGui.TextColored(new Vector4(1f, 0.6f, 0f, 1f), this.localization.Translate("host_timer_display", formattedTime));
                        }
                    }

                    ImGui.Spacing();
                    ImGui.Separator();
                    ImGui.Spacing();

                    this.participantsComponent.Draw();
                    this.DrawBetsAndPayoutsSection();
                }
                else {
                    string stateString = this.localization.Translate($"host_state_{this.presenter.CurrentState.ToString().ToLowerInvariant()}");
                    ImGui.TextColored(new Vector4(0.8f, 0.8f, 0.8f, 1.0f), stateString);
                    ImGui.Spacing();
                    DrawWrappedText(ColorMuted, this.localization.Translate("host_session_inactive_hint"));
                    ImGui.Spacing();
                    if (ImGui.SmallButton(this.localization.Translate("host_open_config_button"))) {
                        this.selectedTab = TabConfig;
                    }
                }
            }
            ImGui.EndChild();

            ImGui.EndTable();
        }
    }

    private void DrawCashboxTab() {
        if (ImGui.BeginChild("GameHostCashboxChild", new Vector2(0, 0), false)) {
            this.DrawSessionLedgerSection(includeLeadingSeparator: false);
        }
        ImGui.EndChild();
    }

    private void DrawConfigurationTab(bool isRunning) {
        if (ImGui.BeginChild("GameHostConfigChild", new Vector2(0, 0), false)) {
            // Section 1: Game & Session registration
            ImGui.TextColored(ColorGold, this.localization.Translate("host_config_section_game"));
            ImGui.Spacing();

            if (ImGui.BeginChild("GameHostConfigGameBox", new Vector2(0, 82f), true)) {
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(this.localization.Translate("host_game_selection"));
                ImGui.SameLine(200f);

                ImGui.BeginDisabled(isRunning);
                var selectedGameName = this.presenter.SelectedGame?.Name ?? this.localization.Translate("host_select_game");
                ImGui.SetNextItemWidth(Math.Min(240f, Math.Max(120f, ImGui.GetContentRegionAvail().X)));
                if (ImGui.BeginCombo("##GameSelection", selectedGameName)) {
                    foreach (var game in this.presenter.AvailableGames) {
                        if (ImGui.Selectable(game.Name, this.presenter.SelectedGame?.Id == game.Id)) {
                            this.presenter.SelectGame(game);
                        }
                    }
                    ImGui.EndCombo();
                }
                ImGui.EndDisabled();

                ImGui.Spacing();

                bool allowJoin = this.presenter.AllowChatRegistration;
                if (ImGui.Checkbox(this.localization.Translate("host_allow_registration"), ref allowJoin)) {
                    this.presenter.AllowChatRegistration = allowJoin;
                }
            }
            ImGui.EndChild();

            ImGui.Spacing();

            // Section 2: Channels & Language
            ImGui.TextColored(ColorGold, this.localization.Translate("host_config_section_channels"));
            ImGui.Spacing();

            if (ImGui.BeginChild("GameHostConfigChannelsBox", new Vector2(0, 120f), true)) {
                ImGui.BeginDisabled(isRunning);

                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(this.localization.Translate("host_broadcast_channel"));
                ImGui.SameLine(200f);
                ImGui.SetNextItemWidth(Math.Min(200f, Math.Max(120f, ImGui.GetContentRegionAvail().X)));
                string broadcastChannelKey = $"channel_{this.presenter.SelectedBroadcastChannel.ToString().ToLowerInvariant()}";
                if (ImGui.BeginCombo("##BroadcastChannel", this.localization.Translate(broadcastChannelKey))) {
                    foreach (GameChatChannel channel in Enum.GetValues(typeof(GameChatChannel))) {
                        if (channel == GameChatChannel.Tell) continue;
                        string channelKey = $"channel_{channel.ToString().ToLowerInvariant()}";
                        if (ImGui.Selectable(this.localization.Translate(channelKey), this.presenter.SelectedBroadcastChannel == channel))
                            this.presenter.SetBroadcastChannel(channel);
                    }
                    ImGui.EndCombo();
                }

                ImGui.Spacing();

                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(this.localization.Translate("host_listening_channels"));
                ImGui.SameLine(200f);
                string channelPreview = this.presenter.SelectedChannels.Count == 0
                    ? this.localization.Translate("host_no_channel")
                    : this.localization.Translate("host_channels_selected", this.presenter.SelectedChannels.Count);
                ImGui.SetNextItemWidth(Math.Min(200f, Math.Max(120f, ImGui.GetContentRegionAvail().X)));
                if (ImGui.BeginCombo("##ListeningChannels", channelPreview)) {
                    foreach (GameChatChannel channel in Enum.GetValues(typeof(GameChatChannel))) {
                        string channelKey = $"channel_{channel.ToString().ToLowerInvariant()}";
                        bool isSelected = this.presenter.SelectedChannels.Contains(channel);
                        if (ImGui.Checkbox(this.localization.Translate(channelKey), ref isSelected))
                            this.presenter.ToggleChannel(channel);
                    }
                    ImGui.EndCombo();
                }

                ImGui.EndDisabled();

                ImGui.Spacing();

                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(this.localization.Translate("host_message_language"));
                ImGui.SameLine(200f);
                ImGui.SetNextItemWidth(Math.Min(200f, Math.Max(120f, ImGui.GetContentRegionAvail().X)));
                if (ImGui.BeginCombo("##MessageLanguage", this.presenter.SelectedMessageLanguage.ToDisplayName())) {
                    foreach (var lang in GameMessageLanguageExtensions.All) {
                        if (ImGui.Selectable(lang.ToDisplayName(), this.presenter.SelectedMessageLanguage == lang)) {
                            this.presenter.SetMessageLanguage(lang);
                        }
                    }
                    ImGui.EndCombo();
                }
            }
            ImGui.EndChild();

            // Section 3: Game Variables
            if (this.presenter.SelectedGame != null && this.presenter.SelectedGame.ExposedVariables.Count > 0) {
                ImGui.Spacing();
                this.variablesComponent.Draw();
            }
        }
        ImGui.EndChild();
    }

    private void DrawMessagesTab() {
        if (ImGui.BeginChild("GameHostMessagesChild", new Vector2(0, 0), false)) {
            this.messagesComponent.Draw(useCollapsingHeader: false);
        }
        ImGui.EndChild();
    }

    private bool HasSessionLedger(out int unsettledCount) {
        unsettledCount = 0;
        var vars = this.presenter.ActiveVariables;
        bool isSlotsLedger = vars.ContainsKey("__slots_player_ledger") ||
                             vars.ContainsKey("slots_session_house_bank") ||
                             vars.ContainsKey("slots_house_bank");
        bool isDerbyLedger = !isSlotsLedger && (
                             vars.ContainsKey("__derby_player_ledger") ||
                             vars.ContainsKey("derby_session_house_bank") ||
                             vars.ContainsKey("derby_house_bank"));

        if (!isSlotsLedger && !isDerbyLedger) return false;

        string ledgerKey = isSlotsLedger ? "__slots_player_ledger" : "__derby_player_ledger";
        if (vars.TryGetValue(ledgerKey, out var ledgerObj) && ledgerObj is Dictionary<string, long> ledger) {
            foreach (var kvp in ledger) {
                if (kvp.Value != 0) unsettledCount++;
            }
        }

        return true;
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
    }

    private void DrawSessionLedgerSection(bool includeLeadingSeparator = true) {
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

        if (includeLeadingSeparator) {
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();
        }

        ImGui.TextUnformatted(this.localization.Translate("host_ledger_header"));
        DrawWrappedText(
            new Vector4(0.95f, 0.80f, 0.35f, 1.0f),
            this.localization.Translate(
                "host_ledger_bank_summary",
                FormatSignedLong(sessionBank),
                FormatSignedLong(totalBank),
                jackpot.ToString("N0", CultureInfo.InvariantCulture)));
        ImGui.Spacing();

        if (ledger == null || ledger.Count == 0) {
            DrawWrappedText(ColorMuted, this.localization.Translate("host_ledger_empty"));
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

    private static void DrawWrappedText(Vector4 color, string text) {
        ImGui.PushStyleColor(ImGuiCol.Text, color);
        ImGui.TextWrapped(text);
        ImGui.PopStyleColor();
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
        this.selectedTab = this.presenter.CurrentState != SessionState.Inactive ? TabSession : TabConfig;
        ImGui.SetWindowFocus();
    }
}