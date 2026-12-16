namespace RolePlayer.UI.EmoteBrowser.Components;

using Dalamud.Bindings.ImGui;
using Dalamud.Game;
using Dalamud.Interface;
using Dalamud.Interface.Textures;
using Dalamud.Plugin.Services;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.UI.EmoteBrowser.Contracts;
using RolePlayer.UI.Localization.Contracts;
using System;
using System.Collections.Generic;
using System.Numerics;

public class EmoteListComponent {
    private IEmoteSelectionState selectionState;
    private IEmoteExecutionService executionService;
    private ILocalizationService localization;
    private ITextureProvider textureProvider;
    private IClientState clientState;
    private EmoteContextMenuComponent contextMenuComponent;

    public EmoteListComponent(
        IEmoteSelectionState selectionState,
        IEmoteExecutionService executionService,
        ILocalizationService localization,
        ITextureProvider textureProvider,
        IClientState clientState,
        EmoteContextMenuComponent contextMenuComponent) {

        this.selectionState = selectionState;
        this.executionService = executionService;
        this.localization = localization;
        this.textureProvider = textureProvider;
        this.clientState = clientState;
        this.contextMenuComponent = contextMenuComponent;
    }

    public void Draw(IEmoteBrowserPresenter presenter, EmoteContext context) {
        bool refreshRequested = false;

        if (ImGui.BeginChild("EmoteListScrollArea", new Vector2(0, 0), false, ImGuiWindowFlags.None)) {
            var tableFlags = ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.Sortable | ImGuiTableFlags.SizingFixedFit;

            foreach (var groupKvp in presenter.OrderedGroups) {
                bool isNodeOpen = true;

                if (context.CurrentGrouping != GroupingMode.None)
                    isNodeOpen = ImGui.CollapsingHeader($"{groupKvp.Key} ({groupKvp.Value.Count})###Header_{groupKvp.Key}", ImGuiTreeNodeFlags.DefaultOpen);

                if (isNodeOpen && ImGui.BeginTable($"AllEmotesTable_{groupKvp.Key}", 4, tableFlags)) {
                    ImGui.TableSetupColumn(this.localization.Translate("browser_col_icon"), ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoSort, 32f);
                    ImGui.TableSetupColumn(this.localization.Translate("browser_col_name"), ImGuiTableColumnFlags.WidthStretch, 0.4f);
                    ImGui.TableSetupColumn(this.localization.Translate("browser_col_command"), ImGuiTableColumnFlags.WidthStretch, 0.4f);
                    ImGui.TableSetupColumn(this.localization.Translate("browser_col_action"), ImGuiTableColumnFlags.WidthFixed | ImGuiTableColumnFlags.NoSort, 40f);
                    ImGui.TableHeadersRow();

                    var sortSpecs = ImGui.TableGetSortSpecs();
                    if (sortSpecs.SpecsDirty) {
                        presenter.SetSort(sortSpecs.Specs.ColumnIndex, sortSpecs.Specs.SortDirection == ImGuiSortDirection.Descending);
                        sortSpecs.SpecsDirty = false;
                    }

                    this.DrawClippedRows(groupKvp.Value, context, ref refreshRequested);
                    ImGui.EndTable();
                }
            }
        }
        ImGui.EndChild();

        if (refreshRequested) presenter.ApplyFilters();
    }

    private void DrawClippedRows(IReadOnlyList<EnrichedEmote> emotes, EmoteContext context, ref bool refreshRequested) {
        var clipper = new ImGuiListClipper();
        clipper.Begin(emotes.Count);

        while (clipper.Step()) {
            for (int row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
                this.DrawEmoteRow(emotes[row], context, ref refreshRequested);
        }
    }

    private void DrawEmoteRow(EnrichedEmote emote, EmoteContext context, ref bool refreshRequested) {
        ImGui.TableNextRow();

        var isSelected = this.selectionState.SelectedEmote?.Id == emote.Id;
        var hasCustomColor = false;

        if (!emote.IsUnlocked) {
            ImGui.PushStyleColor(ImGuiCol.Text, 0xFF808080);
            hasCustomColor = true;
        }
        else if (emote.IsModded) {
            ImGui.PushStyleColor(ImGuiCol.Text, new Vector4(0.2f, 0.8f, 0.2f, 1.0f));
            hasCustomColor = true;
        }

        ImGui.TableNextColumn();
        bool rowClicked = ImGui.Selectable($"##select_{emote.Id}", isSelected, ImGuiSelectableFlags.SpanAllColumns | ImGuiSelectableFlags.AllowItemOverlap, new Vector2(0, 24));
        bool rowDoubleClicked = ImGui.IsItemHovered() && ImGui.IsMouseDoubleClicked(ImGuiMouseButton.Left);

        if (rowClicked) {
            if (rowDoubleClicked) this.selectionState.SelectedEmote = emote;
            else this.selectionState.SelectedEmote = isSelected ? null : emote;
        }

        if (rowDoubleClicked && emote.IsUnlocked)
            this.executionService.ExecuteEmote(emote.Id);

        if (this.contextMenuComponent.Draw(emote, context)) refreshRequested = true;

        ImGui.SameLine();
        this.DrawIconPreview(emote, 24f);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        if (emote.IsModded) ImGui.Text($"★ {emote.Name}");
        else ImGui.TextUnformatted(emote.Name);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        bool showEnglishAlias = this.clientState.ClientLanguage != ClientLanguage.English &&
                                !string.IsNullOrEmpty(emote.EnglishCommand) &&
                                !string.Equals(emote.EnglishCommand, emote.LocalizedCommand, StringComparison.OrdinalIgnoreCase);

        if (showEnglishAlias) ImGui.Text($"{emote.LocalizedCommand} / {emote.EnglishCommand}");
        else ImGui.TextUnformatted(emote.LocalizedCommand);

        ImGui.TableNextColumn();
        if (emote.IsUnlocked) {
            ImGui.PushFont(UiBuilder.IconFont);
            if (ImGui.Button($"{FontAwesomeIcon.Play.ToIconString()}##{emote.Id}", new Vector2(-1, 24)))
                this.executionService.ExecuteEmote(emote.Id);
            ImGui.PopFont();

            if (ImGui.IsItemHovered()) ImGui.SetTooltip(this.localization.Translate("browser_ctx_execute"));
        }

        if (hasCustomColor) ImGui.PopStyleColor();
    }

    private void DrawIconPreview(EnrichedEmote emote, float size) {
        if (emote.IconId == 0) {
            ImGui.Dummy(new Vector2(size, size));
            return;
        }

        try {
            var lookup = new GameIconLookup { IconId = emote.IconId, HiRes = false };
            var iconWrap = this.textureProvider.GetFromGameIcon(lookup).GetWrapOrDefault();

            if (iconWrap != null) {
                var cursorPos = ImGui.GetCursorScreenPos();
                ImGui.Image(iconWrap.Handle, new Vector2(size, size));

                if (emote.HasVariations) {
                    var drawList = ImGui.GetWindowDrawList();
                    ImGui.PushFont(UiBuilder.IconFont);
                    var indicatorText = FontAwesomeIcon.Sync.ToIconString();
                    var textSize = ImGui.CalcTextSize(indicatorText);
                    ImGui.PopFont();

                    var indicatorPos = new Vector2(cursorPos.X + size - textSize.X - 1f, cursorPos.Y + size - textSize.Y - 1f);
                    drawList.AddText(UiBuilder.IconFont, ImGui.GetFontSize(), new Vector2(indicatorPos.X + 1, indicatorPos.Y + 1), 0xFF000000, indicatorText);
                    drawList.AddText(UiBuilder.IconFont, ImGui.GetFontSize(), indicatorPos, 0xFF40DD40, indicatorText);
                }
            }
            else ImGui.Dummy(new Vector2(size, size));
        }
        catch (Exception) {
            ImGui.Dummy(new Vector2(size, size));
        }
    }
}