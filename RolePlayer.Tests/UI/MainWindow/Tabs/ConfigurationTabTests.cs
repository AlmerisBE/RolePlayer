namespace RolePlayer.Tests.UI.MainWindow.Tabs;

using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Macros.Contracts;
using RolePlayer.Core.MetaData.Contracts;
using RolePlayer.UI.Common.Contracts;
using RolePlayer.UI.Hotbar.Contracts;
using RolePlayer.UI.Input.Components;
using RolePlayer.UI.Input.Contracts;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.MainWindow.Components;
using RolePlayer.UI.MainWindow.Contracts;
using RolePlayer.UI.MainWindow.Tabs;
using RolePlayer.UI.MainWindow.Tabs.SubTabs;
using RolePlayer.UI.Themes.Contracts;
using Xunit;

public class ConfigurationTabTests {
    [Fact]
    public void Constructor_OrdersExtraSubTabsBySortOrderAndStartsWithSidePanelClosed() {
        var configService = Substitute.For<IConfigurationService>();
        var contextService = Substitute.For<IContextManagementService>();
        var emoteCache = Substitute.For<IEmoteCache>();
        var hotbarResolver = Substitute.For<IHotbarResolverService>();
        var textureProvider = Substitute.For<ITextureProvider>();
        var localization = Substitute.For<ILocalizationService>();
        var themeService = Substitute.For<IThemeManagementService>();
        var groupService = Substitute.For<IGroupManagementService>();
        var tagService = Substitute.For<ITagManagementService>();
        var helpMarker = Substitute.For<IHelpMarkerComponent>();
        var keyState = Substitute.For<IKeyState>();
        var hotkeyService = Substitute.For<IHotkeyService>();
        var macroService = Substitute.For<IMacroManagementService>();
        var pluginInterface = Substitute.For<IDalamudPluginInterface>();

        localization.Translate("config_tab_config").Returns("Configuration");

        var generalSubTab = new GeneralConfigSubTab(configService, localization, themeService);
        var previewComponent = new HotbarPreviewComponent(configService, contextService, hotbarResolver, textureProvider, localization);
        using var hotbarSubTab = new HotbarConfigSubTab(configService, contextService, emoteCache, hotbarResolver, textureProvider, localization, previewComponent);
        var groupsSubTab = new GroupsConfigSubTab(groupService, localization, helpMarker);
        var tagsSubTab = new TagsConfigSubTab(tagService, localization);
        var contextsSubTab = new ContextsConfigSubTab(contextService, localization, helpMarker);
        using var hotkeyModal = new HotkeyAssignerModal(keyState, hotkeyService, localization, emoteCache, macroService, pluginInterface);
        var hotkeysSubTab = new HotkeysConfigSubTab(configService, hotkeyService, localization, emoteCache, macroService, hotkeyModal);

        var lateSubTab = Substitute.For<IConfigSubTab>();
        lateSubTab.SortOrder.Returns(50);
        lateSubTab.TabName.Returns("Late");

        var earlySubTab = Substitute.For<IConfigSubTab>();
        earlySubTab.SortOrder.Returns(25);
        earlySubTab.TabName.Returns("Mini-HUD");

        using var tab = new ConfigurationTab(
            generalSubTab,
            hotbarSubTab,
            groupsSubTab,
            tagsSubTab,
            contextsSubTab,
            localization,
            hotkeysSubTab,
            new[] { lateSubTab, earlySubTab });

        Assert.Equal("Configuration", tab.TabName);
        Assert.Equal(99, tab.SortOrder);
        Assert.False(tab.IsSidePanelOpen);
        Assert.Equal(2, tab.OrderedExtraSubTabs.Count);
        Assert.Equal("Mini-HUD", tab.OrderedExtraSubTabs[0].TabName);
        Assert.Equal("Late", tab.OrderedExtraSubTabs[1].TabName);
    }
}