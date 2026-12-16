namespace RolePlayer.UI.MainWindow.Tabs;

using Dalamud.Bindings.ImGui;
using RolePlayer.UI.EmoteBrowser.Contracts;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.MainWindow.Contracts;
using RolePlayer.UI.MainWindow.Tabs.SubTabs;
using System;
using System.Collections.Generic;
using System.Linq;

public class ConfigurationTab : IEmoteBrowserTab, IDisposable {
    private ILocalizationService localization;

    public string TabName => this.localization.Translate("config_tab_config");
    public int SortOrder => 99;
    public bool IsSidePanelOpen => this.isHotbarTabActive && this.hotbarConfigSubTab.IsSidePanelOpen;

    private GeneralConfigSubTab generalConfigSubTab;
    private HotbarConfigSubTab hotbarConfigSubTab;
    private GroupsConfigSubTab groupsConfigSubTab;
    private TagsConfigSubTab tagsConfigSubTab;
    private ContextsConfigSubTab contextsConfigSubTab;
    private HotkeysConfigSubTab hotkeysSubTab;
    private IReadOnlyList<IConfigSubTab> extraSubTabs;

    private bool isHotbarTabActive = false;

    public ConfigurationTab(
        GeneralConfigSubTab generalConfigSubTab,
        HotbarConfigSubTab hotbarConfigSubTab,
        GroupsConfigSubTab groupsConfigSubTab,
        TagsConfigSubTab tagsConfigSubTab,
        ContextsConfigSubTab contextsConfigSubTab,
        ILocalizationService localization,
        HotkeysConfigSubTab hotkeysSubTab,
        IEnumerable<IConfigSubTab> extraSubTabs) {

        this.generalConfigSubTab = generalConfigSubTab;
        this.hotbarConfigSubTab = hotbarConfigSubTab;
        this.groupsConfigSubTab = groupsConfigSubTab;
        this.tagsConfigSubTab = tagsConfigSubTab;
        this.contextsConfigSubTab = contextsConfigSubTab;
        this.localization = localization;
        this.hotkeysSubTab = hotkeysSubTab;
        this.extraSubTabs = extraSubTabs.OrderBy(t => t.SortOrder).ToList();
    }

    private void ResetTabStates() {
        this.isHotbarTabActive = false;
    }

    public void Draw() {
        if (ImGui.BeginTabBar("ConfigurationTabBar")) {
            if (ImGui.BeginTabItem(this.localization.Translate("config_tab_general"))) {
                this.ResetTabStates();
                this.generalConfigSubTab.Draw();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(this.localization.Translate("config_tab_contexts"))) {
                this.ResetTabStates();
                this.contextsConfigSubTab.Draw();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(this.localization.Translate("config_tab_hotbars"))) {
                this.ResetTabStates();
                this.isHotbarTabActive = true;
                this.hotbarConfigSubTab.Draw();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(this.hotkeysSubTab.Name)) {
                this.ResetTabStates();
                this.hotkeysSubTab.Draw();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(this.localization.Translate("config_tab_groups"))) {
                this.ResetTabStates();
                this.groupsConfigSubTab.Draw();
                ImGui.EndTabItem();
            }

            if (ImGui.BeginTabItem(this.localization.Translate("config_tab_tags"))) {
                this.ResetTabStates();
                this.tagsConfigSubTab.Draw();
                ImGui.EndTabItem();
            }

            foreach (var subTab in this.extraSubTabs) {
                if (ImGui.BeginTabItem(subTab.TabName)) {
                    this.ResetTabStates();
                    subTab.Draw();
                    ImGui.EndTabItem();
                }
            }

            ImGui.EndTabBar();
        }
    }

    public void DrawSidePanel() {
        if (this.isHotbarTabActive) this.hotbarConfigSubTab.DrawSidePanel();
    }

    public void Dispose() { }
}