namespace RolePlayer.UI.GameDashboard.Windows;

using Dalamud.Bindings.ImGui;
using Dalamud.Interface;
using Dalamud.Interface.Windowing;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.UI.Common.Contracts;
using RolePlayer.UI.GameDashboard.Contracts;
using RolePlayer.UI.Localization.Contracts;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Numerics;

public class CasinoDashboardWindow : Window, ICasinoDashboardWindow {
    private const string TabTables = "tables";
    private const string TabCashbox = "cashbox";
    private const string TabJournal = "journal";
    private const string TabConfig = "config";

    private static readonly Vector4 ColorGreen = new(0.28f, 0.88f, 0.42f, 1.0f);
    private static readonly Vector4 ColorRed = new(0.95f, 0.35f, 0.35f, 1.0f);
    private static readonly Vector4 ColorGold = new(0.95f, 0.78f, 0.25f, 1.0f);
    private static readonly Vector4 ColorBlue = new(0.25f, 0.55f, 0.95f, 1.0f);
    private static readonly Vector4 ColorMuted = new(0.68f, 0.68f, 0.68f, 1.0f);

    private readonly ICasinoDashboardPresenter presenter;
    private readonly ILocalizationService localization;
    private readonly ISidebarNavigationComponent sidebarNavigation;

    private string selectedTab = TabTables;
    private bool pinCashbox;
    private string journalSearchFilter = string.Empty;
    private Guid? journalTableFilter;
    private int journalAudienceFilter; // 0 = All, 1 = Public, 2 = Private (/tell)

    public CasinoDashboardWindow(
        ICasinoDashboardPresenter presenter,
        ILocalizationService localization,
        ISidebarNavigationComponent sidebarNavigation)
        : base("Casino Dashboard###RolePlayer_CasinoDashboard", ImGuiWindowFlags.NoScrollbar) {

        this.presenter = presenter;
        this.localization = localization;
        this.sidebarNavigation = sidebarNavigation;

        this.SizeConstraints = new WindowSizeConstraints {
            MinimumSize = new Vector2(820, 560),
            MaximumSize = new Vector2(float.MaxValue, float.MaxValue)
        };
    }

    public void OpenCasinoWindow() {
        this.IsOpen = true;
        if (!this.presenter.IsCasinoOpen && !this.presenter.IsSoloActive) {
            this.presenter.OpenCasino();
        }
        ImGui.SetWindowFocus();
    }

    public override void Draw() {
        this.DrawTopBanner();

        if (!string.IsNullOrEmpty(this.presenter.LastErrorKey)) {
            ImGui.Spacing();
            ImGui.PushStyleColor(ImGuiCol.Text, ColorRed);
            ImGui.TextWrapped(this.localization.Translate(this.presenter.LastErrorKey));
            ImGui.PopStyleColor();
            ImGui.SameLine();
            if (ImGui.SmallButton("X##DismissCasinoError")) this.presenter.DismissError();
        }

        if (this.presenter.TellWarnings.Count > 0) {
            ImGui.Spacing();
            ImGui.PushStyleColor(ImGuiCol.Text, ColorGold);
            ImGui.TextWrapped(this.localization.Translate("casino_tell_warning", this.presenter.TellWarnings[^1]));
            ImGui.PopStyleColor();
            ImGui.SameLine();
            if (ImGui.SmallButton($"{this.localization.Translate("casino_dismiss")}##DismissTellWarn"))
                this.presenter.DismissTellWarnings();
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        if (ImGui.BeginTable("CasinoShellLayout", 2, ImGuiTableFlags.None)) {
            ImGui.TableSetupColumn("Sidebar", ImGuiTableColumnFlags.WidthFixed, 168f);
            ImGui.TableSetupColumn("Content", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            this.DrawSidebar();

            ImGui.TableNextColumn();
            this.DrawActiveTabContent();

            ImGui.EndTable();
        }

        this.DrawCloseConfirmationPopup();
    }

    private void DrawTopBanner() {
        var summary = this.presenter.BankSummary;

        // Compact 1-line top bar: Live Bank KPIs + Config summary pill on the left, primary session actions on the right
        ImGui.AlignTextToFramePadding();
        var netColor = summary.TotalNet >= 0 ? ColorGreen : ColorRed;
        ImGui.TextColored(netColor, this.localization.Translate("casino_bank_net", FormatSignedLong(summary.TotalNet)));
        if (ImGui.IsItemHovered()) {
            ImGui.SetTooltip(
                $"{this.localization.Translate("casino_bank_banner_title")}\n" +
                $"{this.localization.Translate("casino_bank_settled", FormatSignedLong(summary.SettledNet))}");
        }

        ImGui.SameLine();
        ImGui.TextDisabled("|");
        ImGui.SameLine();
        ImGui.TextColored(ColorGold, this.localization.Translate("casino_bank_to_collect", FormatLong(summary.ToCollectFromPlayers)));
        ImGui.SameLine();
        ImGui.TextDisabled("|");
        ImGui.SameLine();
        ImGui.TextColored(ColorBlue, this.localization.Translate("casino_bank_to_pay", FormatLong(summary.ToPayToPlayers)));

        ImGui.SameLine();
        string pubKey = $"channel_{this.presenter.PublicBroadcastChannel.ToString().ToLowerInvariant()}";
        string tellMode = this.presenter.PreferPrivateTells ? "/tell" : "pub";
        string configPill = $"{this.localization.Translate(pubKey)} · {this.presenter.MessageLanguage.ToDisplayName()} · {tellMode}";
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.22f, 0.22f, 0.25f, 0.70f));
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, new Vector4(0.30f, 0.30f, 0.35f, 0.90f));
        if (ImGui.SmallButton($"{configPill}##CasinoQuickConfig")) {
            this.selectedTab = TabConfig;
        }
        ImGui.PopStyleColor(2);
        if (ImGui.IsItemHovered()) {
            ImGui.SetTooltip(this.localization.Translate("casino_quick_config_tooltip"));
        }

        // Right-aligned primary action buttons
        float iconBtnWidth = 30f;
        string addTableLabel = this.localization.Translate("casino_add_table");
        string openCloseLabel = this.presenter.IsCasinoOpen
            ? this.localization.Translate("casino_close_button")
            : this.localization.Translate("casino_open_button");

        float paddingX = ImGui.GetStyle().FramePadding.X * 2f;
        float spacingX = ImGui.GetStyle().ItemSpacing.X;
        float addBtnWidth = ImGui.CalcTextSize(addTableLabel).X + paddingX + 4f;
        float openCloseBtnWidth = ImGui.CalcTextSize(openCloseLabel).X + paddingX + 4f;
        float totalRightWidth = iconBtnWidth + spacingX + iconBtnWidth + spacingX + addBtnWidth + spacingX + openCloseBtnWidth;

        float lastItemEndX = ImGui.GetItemRectMax().X - ImGui.GetWindowPos().X;
        float rightStartX = ImGui.GetWindowContentRegionMax().X - totalRightWidth;
        if (rightStartX >= lastItemEndX + spacingX) {
            ImGui.SameLine(rightStartX);
        }

        // Pin Cashbox toggle button
        if (this.pinCashbox) {
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.75f, 0.52f, 0.14f, 1.0f));
        }
        ImGui.PushFont(UiBuilder.IconFont);
        if (ImGui.Button($"{FontAwesomeIcon.Thumbtack.ToIconString()}##PinCashboxToggle", new Vector2(iconBtnWidth, 0))) {
            this.pinCashbox = !this.pinCashbox;
        }
        ImGui.PopFont();
        if (this.pinCashbox) {
            ImGui.PopStyleColor();
        }
        if (ImGui.IsItemHovered()) {
            ImGui.SetTooltip(this.localization.Translate(this.pinCashbox ? "casino_unpin_cashbox_tooltip" : "casino_pin_cashbox_tooltip"));
        }

        // Quick Advertise (/shout) button
        ImGui.SameLine();
        bool canAdvertise = this.presenter.IsCasinoOpen && this.presenter.HasActiveTables;
        string preview = this.presenter.AdvertisementPreview;
        ImGui.BeginDisabled(!canAdvertise);
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.75f, 0.52f, 0.14f, 1.0f));
        ImGui.PushFont(UiBuilder.IconFont);
        if (ImGui.Button($"{FontAwesomeIcon.Bullhorn.ToIconString()}##QuickAdvertise", new Vector2(iconBtnWidth, 0))) {
            this.presenter.BroadcastAdvertisement();
        }
        ImGui.PopFont();
        ImGui.PopStyleColor();
        if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) {
            string tip = canAdvertise
                ? $"{this.localization.Translate("casino_ad_button")}\n{preview}\n({preview.Length}/480)"
                : this.localization.Translate("casino_ad_disabled_tooltip");
            ImGui.SetTooltip(tip);
        }
        ImGui.EndDisabled();

        // Add Table button
        ImGui.SameLine();
        ImGui.BeginDisabled(this.presenter.IsSoloActive);
        ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.18f, 0.56f, 0.28f, 1.0f));
        if (ImGui.Button(addTableLabel, new Vector2(addBtnWidth, 0))) {
            this.presenter.AddTable();
            this.selectedTab = TabTables;
        }
        ImGui.PopStyleColor();
        ImGui.EndDisabled();

        // Open / Close Casino button
        ImGui.SameLine();
        if (this.presenter.IsCasinoOpen) {
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.75f, 0.22f, 0.22f, 1.0f));
            if (ImGui.Button(openCloseLabel, new Vector2(openCloseBtnWidth, 0))) {
                this.presenter.RequestCloseCasino();
            }
            ImGui.PopStyleColor();
        }
        else {
            ImGui.BeginDisabled(this.presenter.IsSoloActive);
            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.20f, 0.45f, 0.80f, 1.0f));
            if (ImGui.Button(openCloseLabel, new Vector2(openCloseBtnWidth, 0))) {
                this.presenter.OpenCasino();
            }
            ImGui.PopStyleColor();
            if (this.presenter.IsSoloActive && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) {
                ImGui.SetTooltip(this.localization.Translate("casino_blocked_by_solo"));
            }
            ImGui.EndDisabled();
        }
    }

    private void DrawSidebar() {
        var tables = this.presenter.Tables;
        int runningTables = 0;
        int totalMessages = 0;
        for (int i = 0; i < tables.Count; i++) {
            if (tables[i].Engine != null && tables[i].Engine!.IsRunning) runningTables++;
            totalMessages += tables[i].MessageLog.Count;
        }

        string? tablesBadge = tables.Count > 0 ? tables.Count.ToString(CultureInfo.InvariantCulture) : null;
        Vector4? tablesBadgeColor = runningTables > 0 ? ColorGreen : ColorMuted;

        int pendingCashout = 0;
        int unsettledCount = 0;
        var accounts = this.presenter.FilteredAccounts;
        for (int i = 0; i < accounts.Count; i++) {
            if (accounts[i].Status == CasinoPlayerStatus.PendingCashout) pendingCashout++;
            if (accounts[i].CurrentBalance != 0) unsettledCount++;
        }

        string? cashboxBadge = pendingCashout > 0
            ? pendingCashout.ToString(CultureInfo.InvariantCulture)
            : (unsettledCount > 0 ? unsettledCount.ToString(CultureInfo.InvariantCulture) : null);
        Vector4? cashboxBadgeColor = pendingCashout > 0 ? ColorGold : ColorMuted;

        int tellWarningsCount = this.presenter.TellWarnings.Count;
        string? journalBadge = tellWarningsCount > 0
            ? $"!{tellWarningsCount}"
            : (totalMessages > 0 ? totalMessages.ToString(CultureInfo.InvariantCulture) : null);
        Vector4? journalBadgeColor = tellWarningsCount > 0 ? ColorGold : ColorMuted;

        bool missingChannels = this.presenter.ListeningChannels.Count == 0;
        string? configBadge = missingChannels ? "!" : null;
        Vector4? configBadgeColor = missingChannels ? ColorRed : null;

        var items = new List<SidebarNavItem> {
            new(TabTables, this.localization.Translate("casino_nav_tables"), FontAwesomeIcon.Dice, tablesBadge, tablesBadgeColor),
            new(TabCashbox, this.localization.Translate("casino_nav_cashbox"), FontAwesomeIcon.Coins, cashboxBadge, cashboxBadgeColor),
            new(TabJournal, this.localization.Translate("casino_nav_journal"), FontAwesomeIcon.Book, journalBadge, journalBadgeColor),
            new(TabConfig, this.localization.Translate("casino_nav_config"), FontAwesomeIcon.Cog, configBadge, configBadgeColor)
        };

        this.selectedTab = this.sidebarNavigation.Draw("CasinoSidebarNav", items, this.selectedTab, 162f);
    }

    private void DrawActiveTabContent() {
        switch (this.selectedTab) {
            case TabCashbox:
                this.DrawCashboxTab();
                break;
            case TabJournal:
                this.DrawJournalTab();
                break;
            case TabConfig:
                this.DrawConfigurationTab();
                break;
            default:
                this.DrawTablesTab();
                break;
        }
    }

    private void DrawTablesTab() {
        if (!this.pinCashbox) {
            this.DrawTablesColumn();
            return;
        }

        if (ImGui.BeginTable("CasinoTablesPinnedSplit", 2, ImGuiTableFlags.BordersInnerV | ImGuiTableFlags.Resizable)) {
            ImGui.TableSetupColumn("Tables", ImGuiTableColumnFlags.WidthStretch, 0.62f);
            ImGui.TableSetupColumn("PinnedCashbox", ImGuiTableColumnFlags.WidthStretch, 0.38f);
            ImGui.TableNextRow();

            ImGui.TableNextColumn();
            this.DrawTablesColumn();

            ImGui.TableNextColumn();
            this.DrawCashboxColumn(showPinHint: false);

            ImGui.EndTable();
        }
    }

    private void DrawCashboxTab() {
        var summary = this.presenter.BankSummary;
        float maxX = ImGui.GetWindowContentRegionMax().X;
        float spacingX = ImGui.GetStyle().ItemSpacing.X;

        ImGui.TextUnformatted(this.localization.Translate("casino_bank_banner_title"));

        string netText = this.localization.Translate("casino_bank_net", FormatSignedLong(summary.TotalNet));
        string settledText = this.localization.Translate("casino_bank_settled", FormatSignedLong(summary.SettledNet));
        string collectText = this.localization.Translate("casino_bank_to_collect", FormatLong(summary.ToCollectFromPlayers));
        string payText = this.localization.Translate("casino_bank_to_pay", FormatLong(summary.ToPayToPlayers));

        var kpis = new (Vector4 Color, string Text)[] {
            (summary.TotalNet >= 0 ? ColorGreen : ColorRed, netText),
            (ColorMuted, settledText),
            (ColorGold, collectText),
            (ColorBlue, payText)
        };

        for (int i = 0; i < kpis.Length; i++) {
            float lastEndX = ImGui.GetItemRectMax().X - ImGui.GetWindowPos().X;
            float itemWidth = ImGui.CalcTextSize($"| {kpis[i].Text}").X + spacingX * 2f;
            if (lastEndX + itemWidth <= maxX) {
                ImGui.SameLine();
                ImGui.TextDisabled("|");
                ImGui.SameLine();
            }
            ImGui.TextColored(kpis[i].Color, kpis[i].Text);
        }

        ImGui.Spacing();
        ImGui.Separator();
        ImGui.Spacing();

        this.DrawCashboxColumn(showPinHint: true);
    }

    private void DrawConfigurationTab() {
        if (ImGui.BeginChild("CasinoConfigTabArea", new Vector2(0, 0), false)) {
            // Section 1: Channels & Language
            ImGui.TextColored(ColorGold, this.localization.Translate("casino_config_section_channels"));
            ImGui.Spacing();

            if (ImGui.BeginChild("CasinoConfigChannelsBox", new Vector2(0, 120f), true)) {
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(this.localization.Translate("casino_public_channel"));
                ImGui.SameLine(220f);
                ImGui.SetNextItemWidth(Math.Min(200f, Math.Max(120f, ImGui.GetContentRegionAvail().X)));
                string pubKey = $"channel_{this.presenter.PublicBroadcastChannel.ToString().ToLowerInvariant()}";
                if (ImGui.BeginCombo("##CasinoPublicChannel", this.localization.Translate(pubKey))) {
                    foreach (GameChatChannel ch in Enum.GetValues(typeof(GameChatChannel))) {
                        if (ch == GameChatChannel.Tell) continue;
                        string key = $"channel_{ch.ToString().ToLowerInvariant()}";
                        if (ImGui.Selectable(this.localization.Translate(key), this.presenter.PublicBroadcastChannel == ch))
                            this.presenter.SetPublicBroadcastChannel(ch);
                    }
                    ImGui.EndCombo();
                }

                ImGui.Spacing();

                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(this.localization.Translate("host_listening_channels"));
                ImGui.SameLine(220f);
                ImGui.SetNextItemWidth(Math.Min(200f, Math.Max(120f, ImGui.GetContentRegionAvail().X)));
                string listenPreview = this.presenter.ListeningChannels.Count == 0
                    ? this.localization.Translate("host_no_channel")
                    : this.localization.Translate("host_channels_selected", this.presenter.ListeningChannels.Count);
                if (ImGui.BeginCombo("##CasinoListeningChannels", listenPreview)) {
                    foreach (GameChatChannel ch in Enum.GetValues(typeof(GameChatChannel))) {
                        string key = $"channel_{ch.ToString().ToLowerInvariant()}";
                        bool selected = this.presenter.ListeningChannels.Contains(ch);
                        if (ImGui.Checkbox(this.localization.Translate(key), ref selected))
                            this.presenter.ToggleListeningChannel(ch);
                    }
                    ImGui.EndCombo();
                }

                ImGui.Spacing();

                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(this.localization.Translate("host_message_language"));
                ImGui.SameLine(220f);
                ImGui.SetNextItemWidth(Math.Min(200f, Math.Max(120f, ImGui.GetContentRegionAvail().X)));
                if (ImGui.BeginCombo("##CasinoMessageLanguage", this.presenter.MessageLanguage.ToDisplayName())) {
                    foreach (var lang in GameMessageLanguageExtensions.All) {
                        if (ImGui.Selectable(lang.ToDisplayName(), this.presenter.MessageLanguage == lang)) {
                            this.presenter.MessageLanguage = lang;
                        }
                    }
                    ImGui.EndCombo();
                }
            }
            ImGui.EndChild();

            ImGui.Spacing();

            // Section 2: Private Messages (/tell)
            ImGui.TextColored(ColorGold, this.localization.Translate("casino_config_section_tells"));
            ImGui.Spacing();

            if (ImGui.BeginChild("CasinoConfigTellsBox", new Vector2(0, 108f), true)) {
                bool preferTells = this.presenter.PreferPrivateTells;
                if (ImGui.Checkbox(this.localization.Translate("casino_prefer_tells"), ref preferTells))
                    this.presenter.PreferPrivateTells = preferTells;

                ImGui.Spacing();

                bool fallbackPublic = this.presenter.FallbackToPublicOnTellFailure;
                if (ImGui.Checkbox(this.localization.Translate("casino_tell_fallback"), ref fallbackPublic))
                    this.presenter.FallbackToPublicOnTellFailure = fallbackPublic;

                ImGui.Spacing();

                bool sendTell = this.presenter.SendTellOnSettlement;
                if (ImGui.Checkbox(this.localization.Translate("casino_settle_tell"), ref sendTell))
                    this.presenter.SendTellOnSettlement = sendTell;
            }
            ImGui.EndChild();

            ImGui.Spacing();

            // Section 3: Croupier Advertisement (/shout)
            ImGui.TextColored(ColorGold, this.localization.Translate("casino_config_section_ads"));
            ImGui.Spacing();

            if (ImGui.BeginChild("CasinoConfigAdsBox", new Vector2(0, 175f), true)) {
                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(this.localization.Translate("casino_ad_label"));
                ImGui.SameLine(120f);

                string adIntro = this.presenter.AdvertisementIntro;
                ImGui.SetNextItemWidth(-1f);
                if (ImGui.InputTextWithHint("##CasinoAdIntro", this.localization.Translate("casino_ad_intro_hint"), ref adIntro, 200)) {
                    this.presenter.AdvertisementIntro = adIntro;
                }

                ImGui.Spacing();

                ImGui.AlignTextToFramePadding();
                ImGui.TextUnformatted(this.localization.Translate("casino_public_channel"));
                ImGui.SameLine(120f);
                ImGui.SetNextItemWidth(130f);
                string adChanKey = $"channel_{this.presenter.AdvertisementChannel.ToString().ToLowerInvariant()}";
                if (ImGui.BeginCombo("##CasinoAdChannel", this.localization.Translate(adChanKey))) {
                    var adChannels = new[] { GameChatChannel.Shout, GameChatChannel.Yell, GameChatChannel.Say };
                    foreach (var ch in adChannels) {
                        string key = $"channel_{ch.ToString().ToLowerInvariant()}";
                        if (ImGui.Selectable(this.localization.Translate(key), this.presenter.AdvertisementChannel == ch)) {
                            this.presenter.AdvertisementChannel = ch;
                        }
                    }
                    ImGui.EndCombo();
                }

                ImGui.SameLine();
                bool canAdvertise = this.presenter.IsCasinoOpen && this.presenter.HasActiveTables;
                string preview = this.presenter.AdvertisementPreview;
                ImGui.BeginDisabled(!canAdvertise);
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.75f, 0.52f, 0.14f, 1.0f));
                if (ImGui.Button(this.localization.Translate("casino_ad_button"))) {
                    this.presenter.BroadcastAdvertisement();
                }
                ImGui.PopStyleColor();
                if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled)) {
                    string tip = canAdvertise
                        ? $"{preview}\n({preview.Length}/480)"
                        : this.localization.Translate("casino_ad_disabled_tooltip");
                    ImGui.SetTooltip(tip);
                }
                ImGui.EndDisabled();

                ImGui.SameLine();
                ImGui.TextDisabled($"({preview.Length}/480)");

                ImGui.Spacing();
                ImGui.Separator();
                ImGui.Spacing();

                ImGui.TextDisabled(this.localization.Translate("casino_ad_preview_label"));
                if (string.IsNullOrWhiteSpace(preview)) {
                    ImGui.PushStyleColor(ImGuiCol.Text, ColorMuted);
                    ImGui.TextWrapped(this.localization.Translate("casino_ad_disabled_tooltip"));
                    ImGui.PopStyleColor();
                }
                else {
                    ImGui.TextWrapped(preview);
                }
            }
            ImGui.EndChild();
        }
        ImGui.EndChild();
    }

    private void DrawJournalTab() {
        var tables = this.presenter.Tables;

        // Tell warnings summary if any
        if (this.presenter.TellWarnings.Count > 0) {
            if (ImGui.CollapsingHeader(
                this.localization.Translate("casino_journal_tell_warnings", this.presenter.TellWarnings.Count),
                ImGuiTreeNodeFlags.DefaultOpen)) {
                for (int i = this.presenter.TellWarnings.Count - 1; i >= 0; i--) {
                    ImGui.TextColored(ColorGold, $"• {this.presenter.TellWarnings[i]}");
                }
                ImGui.Spacing();
                if (ImGui.SmallButton(this.localization.Translate("casino_dismiss"))) {
                    this.presenter.DismissTellWarnings();
                }
                ImGui.Spacing();
            }
            ImGui.Separator();
            ImGui.Spacing();
        }

        // Filter bar
        string tableFilterLabel = this.localization.Translate("casino_journal_all_tables");
        if (this.journalTableFilter.HasValue) {
            var matched = tables.FirstOrDefault(t => t.TableId == this.journalTableFilter.Value);
            if (matched != null) tableFilterLabel = matched.DisplayLabel;
            else this.journalTableFilter = null;
        }

        ImGui.SetNextItemWidth(175f);
        if (ImGui.BeginCombo("##JournalTableFilter", tableFilterLabel)) {
            if (ImGui.Selectable(this.localization.Translate("casino_journal_all_tables"), !this.journalTableFilter.HasValue)) {
                this.journalTableFilter = null;
            }
            for (int i = 0; i < tables.Count; i++) {
                var t = tables[i];
                if (ImGui.Selectable($"{t.DisplayLabel}##JT_{i}", this.journalTableFilter == t.TableId)) {
                    this.journalTableFilter = t.TableId;
                }
            }
            ImGui.EndCombo();
        }

        ImGui.SameLine();
        string audienceLabel = this.journalAudienceFilter switch {
            1 => this.localization.Translate("casino_journal_filter_public"),
            2 => this.localization.Translate("casino_journal_filter_private"),
            _ => this.localization.Translate("casino_filter_all")
        };
        ImGui.SetNextItemWidth(120f);
        if (ImGui.BeginCombo("##JournalAudienceFilter", audienceLabel)) {
            if (ImGui.Selectable(this.localization.Translate("casino_filter_all"), this.journalAudienceFilter == 0))
                this.journalAudienceFilter = 0;
            if (ImGui.Selectable(this.localization.Translate("casino_journal_filter_public"), this.journalAudienceFilter == 1))
                this.journalAudienceFilter = 1;
            if (ImGui.Selectable(this.localization.Translate("casino_journal_filter_private"), this.journalAudienceFilter == 2))
                this.journalAudienceFilter = 2;
            ImGui.EndCombo();
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputTextWithHint("##JournalSearch", this.localization.Translate("casino_journal_search"), ref this.journalSearchFilter, 64);

        ImGui.Spacing();

        if (ImGui.BeginTabBar("CasinoConsolidatedJournalTabs")) {
            if (ImGui.BeginTabItem(this.localization.Translate("casino_tab_messages"))) {
                this.DrawConsolidatedMessages(tables);
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(this.localization.Translate("casino_journal_rounds_tab"))) {
                this.DrawConsolidatedRounds(tables);
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }
    }

    private void DrawConsolidatedMessages(IReadOnlyList<CasinoTableInstance> tables) {
        var entries = new List<(string Alias, CasinoTableMessageEntry Entry)>();
        for (int t = 0; t < tables.Count; t++) {
            var table = tables[t];
            if (this.journalTableFilter.HasValue && table.TableId != this.journalTableFilter.Value) continue;

            for (int m = 0; m < table.MessageLog.Count; m++) {
                var msg = table.MessageLog[m];
                if (this.journalAudienceFilter == 1 && msg.Audience != MessageAudience.Public) continue;
                if (this.journalAudienceFilter == 2 && msg.Audience == MessageAudience.Public) continue;

                if (!string.IsNullOrWhiteSpace(this.journalSearchFilter)) {
                    bool matches =
                        msg.Message.Contains(this.journalSearchFilter, StringComparison.OrdinalIgnoreCase) ||
                        msg.TargetPlayer.Contains(this.journalSearchFilter, StringComparison.OrdinalIgnoreCase) ||
                        table.Alias.Contains(this.journalSearchFilter, StringComparison.OrdinalIgnoreCase);
                    if (!matches) continue;
                }

                entries.Add((table.Alias, msg));
            }
        }

        entries.Sort((a, b) => b.Entry.TimestampUtc.CompareTo(a.Entry.TimestampUtc));

        if (ImGui.BeginChild("CasinoConsolidatedMessagesScroll", new Vector2(0, 0), true)) {
            if (entries.Count == 0) {
                ImGui.TextDisabled(this.localization.Translate("casino_journal_no_messages"));
            }
            else {
                for (int i = 0; i < entries.Count; i++) {
                    var (alias, entry) = entries[i];
                    ImGui.TextDisabled($"{entry.TimestampUtc:HH:mm:ss}");
                    ImGui.SameLine();
                    ImGui.TextColored(ColorGold, $"[!{alias}]");
                    ImGui.SameLine();

                    if (entry.Audience == MessageAudience.Public) {
                        ImGui.TextDisabled("[PUB]");
                    }
                    else {
                        ImGui.TextColored(ColorBlue, $"[/tell {entry.TargetPlayer}]");
                    }

                    ImGui.SameLine();
                    ImGui.TextWrapped(entry.Message);
                }
            }
        }
        ImGui.EndChild();
    }

    private void DrawConsolidatedRounds(IReadOnlyList<CasinoTableInstance> tables) {
        var rounds = new List<(string TableLabel, CasinoRoundHistoryEntry Entry)>();
        for (int t = 0; t < tables.Count; t++) {
            var table = tables[t];
            if (this.journalTableFilter.HasValue && table.TableId != this.journalTableFilter.Value) continue;

            for (int r = 0; r < table.RoundHistory.Count; r++) {
                var round = table.RoundHistory[r];
                if (!string.IsNullOrWhiteSpace(this.journalSearchFilter)) {
                    bool matches =
                        table.DisplayLabel.Contains(this.journalSearchFilter, StringComparison.OrdinalIgnoreCase) ||
                        round.Payouts.Any(p => p.PlayerName.Contains(this.journalSearchFilter, StringComparison.OrdinalIgnoreCase));
                    if (!matches) continue;
                }
                rounds.Add((table.DisplayLabel, round));
            }
        }

        rounds.Sort((a, b) => b.Entry.RecordedAtUtc.CompareTo(a.Entry.RecordedAtUtc));

        if (ImGui.BeginChild("CasinoConsolidatedRoundsScroll", new Vector2(0, 0), true)) {
            if (rounds.Count == 0) {
                ImGui.TextDisabled(this.localization.Translate("casino_no_payouts_yet"));
            }
            else {
                for (int i = 0; i < rounds.Count; i++) {
                    var (tableLabel, round) = rounds[i];
                    ImGui.TextColored(ColorGold, tableLabel);
                    ImGui.SameLine();
                    ImGui.TextDisabled($"#{round.RoundNumber} ({round.RecordedAtUtc:HH:mm:ss} UTC)");
                    this.DrawPayoutsTable($"ConsolidatedRound_{i}", round.Payouts);
                    ImGui.Spacing();
                }
            }
        }
        ImGui.EndChild();
    }

    private void DrawTablesColumn() {
        var tables = this.presenter.Tables;
        float availWidth = ImGui.GetContentRegionAvail().X;
        float availHeight = ImGui.GetContentRegionAvail().Y;
        float cardsHeight = this.presenter.SelectedTable != null ? Math.Max(200f, availHeight * 0.46f) : availHeight;
        int gridCols = availWidth >= 860f ? 3 : (availWidth >= 460f ? 2 : 1);

        if (ImGui.BeginChild("CasinoTableCardsArea", new Vector2(0, cardsHeight), false)) {
            if (tables.Count == 0) {
                ImGui.TextDisabled(this.localization.Translate("casino_no_tables"));
            }
            else if (ImGui.BeginTable("CasinoCardsGrid", gridCols, ImGuiTableFlags.SizingStretchSame)) {
                for (int i = 0; i < tables.Count; i++) {
                    if (i % gridCols == 0) ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    this.DrawTableCard(tables[i], i);
                }
                ImGui.EndTable();
            }
        }
        ImGui.EndChild();

        var selectedTable = this.presenter.SelectedTable;
        if (selectedTable != null) {
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            if (ImGui.BeginChild("CasinoTableDetailArea", new Vector2(0, 0), true)) {
                this.DrawSelectedTableDetails(selectedTable);
            }
            ImGui.EndChild();
        }
    }

    private void DrawTableCard(CasinoTableInstance table, int index) {
        bool isSelected = this.presenter.SelectedTableId == table.TableId;
        bool isRunning = table.Engine != null && table.Engine.IsRunning;

        ImGui.PushID($"TableCard_{index}_{table.TableId}");

        if (isSelected) {
            ImGui.PushStyleColor(ImGuiCol.Border, ColorGold);
        }

        float cardHeight = isRunning ? 122f : 148f;
        if (ImGui.BeginChild($"CardBody_{index}", new Vector2(-1, cardHeight), true, ImGuiWindowFlags.NoScrollbar)) {
            // Header line: Game Name + Alias + Stage badge
            if (ImGui.Selectable($"##SelectCard_{index}", isSelected, ImGuiSelectableFlags.AllowItemOverlap, new Vector2(0, 22f))) {
                this.presenter.SelectTable(table.TableId);
            }
            ImGui.SameLine(8f);
            ImGui.TextUnformatted($"{table.Game.Name} (!{table.Alias})");

            string badgeText = !isRunning
                ? this.localization.Translate("host_state_inactive")
                : (table.IsPaused ? this.localization.Translate("casino_table_paused") : table.Engine!.CurrentStageName);
            var badgeColor = !isRunning ? ColorMuted : (table.IsPaused ? ColorGold : ColorGreen);

            ImGui.TextColored(badgeColor, $"● {badgeText}");

            // Game & Alias editors (shown only when stopped to keep active cards clean)
            if (!isRunning) {
                ImGui.SetNextItemWidth(140f);
                if (ImGui.BeginCombo("##CardGame", table.Game.Name)) {
                    foreach (var game in this.presenter.AvailableGames) {
                        if (ImGui.Selectable(game.Name, game.Id == table.Game.Id)) {
                            this.presenter.UpdateTableGame(table.TableId, game);
                        }
                    }
                    ImGui.EndCombo();
                }

                ImGui.SameLine();
                string aliasBuf = table.Alias;
                ImGui.SetNextItemWidth(75f);
                if (ImGui.InputTextWithHint("##CardAlias", "alias", ref aliasBuf, 24, ImGuiInputTextFlags.EnterReturnsTrue)) {
                    this.presenter.UpdateTableAlias(table.TableId, aliasBuf);
                }
            }

            // Metrics: seated/participants, bets & pot, timer
            int participantsCount = Math.Max(
                table.Engine?.Participants.Count ?? 0,
                this.presenter.GetSeatedPlayers(table.TableId).Count);
            int betsCount = table.Engine?.ActiveBets.Count ?? 0;
            long pot = table.TotalBetPool;

            ImGui.TextDisabled(this.localization.Translate("casino_card_metrics", participantsCount, betsCount, FormatLong(pot)));

            var timers = table.Engine?.RemainingTimers;
            if (timers != null && timers.Count > 0) {
                ImGui.SameLine();
                var t = timers[0];
                ImGui.TextColored(ColorGold, $"{Math.Floor(t.TotalMinutes):00}:{t.Seconds:00}");
            }

            // Quick action buttons
            if (!isRunning) {
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.18f, 0.56f, 0.28f, 1.0f));
                if (ImGui.SmallButton(this.localization.Translate("casino_table_start"))) {
                    this.presenter.StartTable(table.TableId);
                    this.presenter.SelectTable(table.TableId);
                }
                ImGui.PopStyleColor();
            }
            else {
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.20f, 0.45f, 0.80f, 1.0f));
                if (ImGui.SmallButton(this.localization.Translate("casino_table_next"))) {
                    this.presenter.AdvanceTableStage(table.TableId);
                }
                ImGui.PopStyleColor();

                ImGui.SameLine();
                string pauseLabel = table.IsPaused
                    ? this.localization.Translate("casino_table_resume")
                    : this.localization.Translate("casino_table_pause");
                if (ImGui.SmallButton(pauseLabel)) {
                    this.presenter.PauseOrResumeTable(table.TableId);
                }

                ImGui.SameLine();
                ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.75f, 0.22f, 0.22f, 1.0f));
                if (ImGui.SmallButton(this.localization.Translate("casino_table_stop"))) {
                    this.presenter.StopTable(table.TableId);
                }
                ImGui.PopStyleColor();
            }

            ImGui.SameLine();
            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.SmallButton($"{FontAwesomeIcon.Trash.ToIconString()}##DelTable")) {
                this.presenter.RemoveTable(table.TableId);
            }
            ImGui.PopFont();
        }
        ImGui.EndChild();

        if (isSelected) {
            ImGui.PopStyleColor();
        }

        ImGui.PopID();
    }

    private void DrawSelectedTableDetails(CasinoTableInstance table) {
        ImGui.TextColored(ColorGold, $"{table.Game.Name} (!{table.Alias})");
        if (table.Engine != null && table.Engine.IsRunning) {
            ImGui.SameLine();
            ImGui.TextDisabled($"— {table.Engine.CurrentStageName}");
            if (!string.IsNullOrWhiteSpace(table.Engine.CurrentStageDescription)) {
                ImGui.TextWrapped(table.Engine.CurrentStageDescription);
            }
        }

        ImGui.Spacing();

        if (ImGui.BeginTabBar("CasinoTableDetailTabs")) {
            if (ImGui.BeginTabItem(this.localization.Translate("casino_tab_results_bets"))) {
                this.DrawTableBetsAndResults(table);
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(this.localization.Translate("casino_tab_players"))) {
                this.DrawTableSeatedPlayers(table);
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(this.localization.Translate("casino_tab_variables"))) {
                this.DrawTableVariables(table);
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(this.localization.Translate("casino_tab_messages"))) {
                this.DrawTableMessages(table);
                ImGui.EndTabItem();
            }

            ImGui.EndTabBar();
        }
    }

    private void DrawTableBetsAndResults(CasinoTableInstance table) {
        var activeBets = table.Engine?.ActiveBets ?? Array.Empty<PlayerBet>();
        ImGui.TextUnformatted(this.localization.Translate("host_bets_header", FormatLong(table.TotalBetPool)));

        if (activeBets.Count == 0) {
            ImGui.TextDisabled(this.localization.Translate("host_no_active_bets"));
        }
        else if (ImGui.BeginTable("CasinoActiveBets", 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit)) {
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
                ImGui.Text($"{FormatLong(bet.Amount)}g");
            }
            ImGui.EndTable();
        }

        ImGui.Spacing();
        ImGui.TextUnformatted(this.localization.Translate("host_last_payouts_header"));
        var lastPayouts = table.Engine?.LastRoundPayouts ?? Array.Empty<PayoutRecord>();
        if (lastPayouts.Count == 0) {
            ImGui.TextDisabled(this.localization.Translate("casino_no_payouts_yet"));
        }
        else {
            DrawPayoutsTable("CasinoLastPayouts", lastPayouts);
        }

        if (table.RoundHistory.Count > 0) {
            ImGui.Spacing();
            if (ImGui.CollapsingHeader(this.localization.Translate("casino_round_history", table.RoundHistory.Count))) {
                for (int r = table.RoundHistory.Count - 1; r >= 0; r--) {
                    var entry = table.RoundHistory[r];
                    ImGui.TextDisabled($"#{entry.RoundNumber} ({entry.RecordedAtUtc:HH:mm:ss} UTC)");
                    DrawPayoutsTable($"RoundHist_{r}", entry.Payouts);
                }
            }
        }
    }

    private void DrawPayoutsTable(string tableId, IReadOnlyList<PayoutRecord> payouts) {
        if (!ImGui.BeginTable(tableId, 3, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit)) return;

        ImGui.TableSetupColumn(this.localization.Translate("host_col_player"), ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(this.localization.Translate("host_payout_outcome"), ImGuiTableColumnFlags.WidthFixed, 110f);
        ImGui.TableSetupColumn(this.localization.Translate("host_payout_amount"), ImGuiTableColumnFlags.WidthFixed, 130f);
        ImGui.TableHeadersRow();

        for (int i = 0; i < payouts.Count; i++) {
            var rec = payouts[i];
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(rec.PlayerName);
            ImGui.TableNextColumn();
            ImGui.TextUnformatted(rec.OutcomeLabel);
            ImGui.TableNextColumn();
            var color = rec.NetProfit > 0 ? ColorGreen : (rec.NetProfit < 0 ? ColorRed : ColorMuted);
            ImGui.TextColored(color, $"{FormatLong(rec.TotalPayout)}g ({FormatSignedLong(rec.NetProfit)}g)");
        }

        ImGui.EndTable();
    }

    private void DrawTableSeatedPlayers(CasinoTableInstance table) {
        string targetName = this.presenter.CurrentTargetName;
        bool hasTarget = !string.IsNullOrWhiteSpace(targetName);

        ImGui.BeginDisabled(!hasTarget);
        string btnText = hasTarget
            ? this.localization.Translate("casino_assign_target", targetName)
            : this.localization.Translate("casino_assign_target_none");
        if (ImGui.Button(btnText)) {
            this.presenter.AssignTargetToSelectedTable();
        }
        ImGui.EndDisabled();

        ImGui.Spacing();

        var seated = this.presenter.GetSeatedPlayers(table.TableId);
        if (seated.Count == 0) {
            ImGui.TextDisabled(this.localization.Translate("host_no_participants"));
            return;
        }

        for (int i = 0; i < seated.Count; i++) {
            string player = seated[i];
            ImGui.TextUnformatted($"• {player}");
            ImGui.SameLine();
            if (ImGui.SmallButton($"X##Unseat_{i}")) {
                this.presenter.UnseatPlayer(player);
            }
        }
    }

    private void DrawTableVariables(CasinoTableInstance table) {
        var exposed = table.Game.ExposedVariables;
        if (exposed == null || exposed.Count == 0) {
            ImGui.TextDisabled(this.localization.Translate("casino_no_variables"));
            return;
        }

        var vars = table.Engine != null && table.Engine.IsRunning
            ? table.Engine.Variables
            : table.Game.InitialVariables;

        for (int i = 0; i < exposed.Count; i++) {
            var def = exposed[i];
            vars.TryGetValue(def.Key, out var currentVal);

            ImGui.PushID($"CasinoVar_{i}_{def.Key}");
            ImGui.AlignTextToFramePadding();
            ImGui.TextUnformatted(def.Label);
            ImGui.SameLine(220f);
            ImGui.SetNextItemWidth(140f);

            if (def.Type.Equals("Bool", StringComparison.OrdinalIgnoreCase)) {
                bool bVal = currentVal is bool b ? b : (currentVal != null && bool.TryParse(currentVal.ToString(), out var pb) && pb);
                if (ImGui.Checkbox("##BoolVal", ref bVal)) {
                    this.presenter.SetTableVariable(table.TableId, def.Key, bVal);
                }
            }
            else if (def.Type.Equals("Number", StringComparison.OrdinalIgnoreCase)) {
                int iVal = currentVal is int iv ? iv : (currentVal is long lv ? (int)Math.Clamp(lv, int.MinValue, int.MaxValue) : 0);
                if (ImGui.InputInt("##IntVal", ref iVal)) {
                    this.presenter.SetTableVariable(table.TableId, def.Key, (long)iVal);
                }
            }
            else {
                string sVal = currentVal?.ToString() ?? string.Empty;
                if (ImGui.InputText("##StrVal", ref sVal, 128)) {
                    this.presenter.SetTableVariable(table.TableId, def.Key, sVal);
                }
            }

            ImGui.PopID();
        }
    }

    private void DrawTableMessages(CasinoTableInstance table) {
        if (table.MessageLog.Count == 0) {
            ImGui.TextDisabled(this.localization.Translate("casino_no_messages"));
            return;
        }

        for (int i = table.MessageLog.Count - 1; i >= 0; i--) {
            var entry = table.MessageLog[i];
            string tag = entry.Audience == MessageAudience.Public ? "[PUB]" : $"[/tell {entry.TargetPlayer}]";
            ImGui.TextDisabled($"{entry.TimestampUtc:HH:mm:ss} {tag}");
            ImGui.SameLine();
            ImGui.TextWrapped(entry.Message);
        }
    }

    private void DrawCashboxColumn(bool showPinHint) {
        ImGui.TextUnformatted(this.localization.Translate("casino_cashbox_title"));

        if (showPinHint) {
            ImGui.SameLine();
            bool pinned = this.pinCashbox;
            if (ImGui.Checkbox(this.localization.Translate("casino_pin_cashbox_label"), ref pinned)) {
                this.pinCashbox = pinned;
            }
        }

        // Filter & sort bar
        string search = this.presenter.PlayerSearchFilter;
        ImGui.SetNextItemWidth(140f);
        if (ImGui.InputTextWithHint("##PlayerSearch", this.localization.Translate("casino_search_player"), ref search, 64)) {
            this.presenter.PlayerSearchFilter = search;
        }

        ImGui.SameLine();
        ImGui.SetNextItemWidth(115f);
        string statusLabel = this.presenter.PlayerStatusFilter.HasValue
            ? this.FormatStatusLabel(this.presenter.PlayerStatusFilter.Value)
            : this.localization.Translate("casino_filter_all");
        if (ImGui.BeginCombo("##StatusFilter", statusLabel)) {
            if (ImGui.Selectable(this.localization.Translate("casino_filter_all"), !this.presenter.PlayerStatusFilter.HasValue))
                this.presenter.PlayerStatusFilter = null;
            foreach (CasinoPlayerStatus st in Enum.GetValues(typeof(CasinoPlayerStatus))) {
                if (ImGui.Selectable(this.FormatStatusLabel(st), this.presenter.PlayerStatusFilter == st))
                    this.presenter.PlayerStatusFilter = st;
            }
            ImGui.EndCombo();
        }

        ImGui.SameLine();
        bool sendTell = this.presenter.SendTellOnSettlement;
        if (ImGui.Checkbox(this.localization.Translate("casino_settle_tell"), ref sendTell))
            this.presenter.SendTellOnSettlement = sendTell;

        ImGui.Spacing();

        var accounts = this.presenter.FilteredAccounts;
        float availY = ImGui.GetContentRegionAvail().Y;
        float listHeight = this.presenter.SelectedPlayerAccount != null ? Math.Max(180f, availY * 0.58f) : availY;

        if (ImGui.BeginChild("CasinoCashboxTableArea", new Vector2(0, listHeight), false)) {
            if (accounts.Count == 0) {
                ImGui.TextDisabled(this.localization.Translate("host_ledger_empty"));
            }
            else if (ImGui.BeginTable("CasinoPlayersTable", 5, ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.ScrollY)) {
                ImGui.TableSetupColumn(this.localization.Translate("host_col_player"), ImGuiTableColumnFlags.WidthStretch);
                ImGui.TableSetupColumn(this.localization.Translate("casino_col_table"), ImGuiTableColumnFlags.WidthFixed, 62f);
                ImGui.TableSetupColumn(this.localization.Translate("casino_col_status"), ImGuiTableColumnFlags.WidthFixed, 88f);
                ImGui.TableSetupColumn(this.localization.Translate("host_ledger_balance"), ImGuiTableColumnFlags.WidthFixed, 128f);
                ImGui.TableSetupColumn(this.localization.Translate("config_common_actions"), ImGuiTableColumnFlags.WidthFixed, 58f);
                ImGui.TableHeadersRow();

                for (int i = 0; i < accounts.Count; i++) {
                    var acc = accounts[i];
                    bool selected = string.Equals(this.presenter.SelectedPlayerName, acc.PlayerName, StringComparison.OrdinalIgnoreCase);

                    ImGui.TableNextRow();
                    ImGui.TableNextColumn();
                    if (ImGui.Selectable($"{acc.PlayerName}##PlRow_{i}", selected, ImGuiSelectableFlags.SpanAllColumns | ImGuiSelectableFlags.AllowItemOverlap)) {
                        this.presenter.SelectPlayer(acc.PlayerName);
                    }

                    ImGui.TableNextColumn();
                    string? alias = this.presenter.GetPlayerActiveTableAlias(acc.PlayerName);
                    ImGui.TextDisabled(string.IsNullOrEmpty(alias) ? "-" : $"!{alias}");

                    ImGui.TableNextColumn();
                    var stColor = acc.Status switch {
                        CasinoPlayerStatus.PendingCashout => ColorGold,
                        CasinoPlayerStatus.InGame => ColorBlue,
                        _ => ColorMuted
                    };
                    ImGui.TextColored(stColor, this.FormatStatusLabel(acc.Status));

                    ImGui.TableNextColumn();
                    if (acc.CurrentBalance > 0) {
                        ImGui.TextColored(ColorGreen, this.localization.Translate("host_ledger_bank_pays", FormatLong(acc.CurrentBalance)));
                    }
                    else if (acc.CurrentBalance < 0) {
                        ImGui.TextColored(ColorRed, this.localization.Translate("host_ledger_player_owes", FormatLong(Math.Abs(acc.CurrentBalance))));
                    }
                    else {
                        ImGui.TextDisabled("0g");
                    }

                    ImGui.TableNextColumn();
                    bool disabled = acc.CurrentBalance == 0 && acc.Status == CasinoPlayerStatus.Settled;
                    ImGui.BeginDisabled(disabled);
                    if (ImGui.SmallButton($"{this.localization.Translate("casino_settle_button")}##Settle_{i}")) {
                        this.presenter.SettlePlayer(acc.PlayerName);
                    }
                    ImGui.EndDisabled();
                }

                ImGui.EndTable();
            }
        }
        ImGui.EndChild();

        var selectedAcc = this.presenter.SelectedPlayerAccount;
        if (selectedAcc != null) {
            ImGui.Spacing();
            ImGui.Separator();
            ImGui.Spacing();

            if (ImGui.BeginChild("CasinoPlayerDetailArea", new Vector2(0, 0), true)) {
                ImGui.TextColored(ColorGold, selectedAcc.PlayerName);
                ImGui.SameLine();
                ImGui.TextDisabled($"({this.FormatStatusLabel(selectedAcc.Status)})");

                ImGui.Spacing();
                ImGui.TextDisabled(this.localization.Translate("casino_player_breakdown"));
                if (selectedAcc.BreakdownByTable.Count == 0) {
                    ImGui.TextDisabled("0g");
                }
                else {
                    foreach (var kvp in selectedAcc.BreakdownByTable.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase)) {
                        var c = kvp.Value > 0 ? ColorGreen : (kvp.Value < 0 ? ColorRed : ColorMuted);
                        ImGui.TextColored(c, $"• {kvp.Key} : {FormatSignedLong(kvp.Value)}g");
                    }
                }

                if (selectedAcc.SettlementHistory.Count > 0) {
                    ImGui.Spacing();
                    ImGui.TextDisabled(this.localization.Translate("casino_player_history"));
                    for (int h = selectedAcc.SettlementHistory.Count - 1; h >= 0; h--) {
                        var rec = selectedAcc.SettlementHistory[h];
                        string desc = rec.AmountSettled > 0
                            ? this.localization.Translate("host_ledger_bank_pays", FormatLong(rec.AmountSettled))
                            : (rec.AmountSettled < 0
                                ? this.localization.Translate("host_ledger_player_owes", FormatLong(Math.Abs(rec.AmountSettled)))
                                : "0g");
                        ImGui.TextDisabled($"• {rec.SettledAtUtc:HH:mm:ss} UTC — {desc}");
                    }
                }
            }
            ImGui.EndChild();
        }
    }

    private void DrawCloseConfirmationPopup() {
        if (this.presenter.ShowCloseConfirmation) {
            ImGui.OpenPopup("ConfirmCloseCasinoModal");
        }

        if (ImGui.BeginPopupModal("ConfirmCloseCasinoModal", ImGuiWindowFlags.AlwaysAutoResize)) {
            ImGui.TextWrapped(this.localization.Translate("casino_close_confirm_body"));
            ImGui.Spacing();

            var summary = this.presenter.BankSummary;
            ImGui.TextColored(ColorGold, this.localization.Translate("casino_bank_to_collect", FormatLong(summary.ToCollectFromPlayers)));
            ImGui.TextColored(ColorBlue, this.localization.Translate("casino_bank_to_pay", FormatLong(summary.ToPayToPlayers)));
            ImGui.Spacing();

            ImGui.PushStyleColor(ImGuiCol.Button, new Vector4(0.75f, 0.22f, 0.22f, 1.0f));
            if (ImGui.Button(this.localization.Translate("casino_close_confirm_yes"), new Vector2(140, 0))) {
                this.presenter.ConfirmCloseCasino();
                ImGui.CloseCurrentPopup();
            }
            ImGui.PopStyleColor();

            ImGui.SameLine();
            if (ImGui.Button(this.localization.Translate("casino_close_confirm_cancel"), new Vector2(120, 0))) {
                this.presenter.CancelCloseCasino();
                ImGui.CloseCurrentPopup();
            }

            ImGui.EndPopup();
        }
    }

    private string FormatStatusLabel(CasinoPlayerStatus status) {
        return status switch {
            CasinoPlayerStatus.PendingCashout => this.localization.Translate("casino_status_cashout"),
            CasinoPlayerStatus.Settled => this.localization.Translate("casino_status_settled"),
            _ => this.localization.Translate("casino_status_ingame")
        };
    }

    private static string FormatLong(long value) => value.ToString("N0", CultureInfo.InvariantCulture);

    private static string FormatSignedLong(long value) {
        if (value > 0) return $"+{value.ToString("N0", CultureInfo.InvariantCulture)}";
        if (value < 0) return $"-{Math.Abs(value).ToString("N0", CultureInfo.InvariantCulture)}";
        return "0";
    }
}
