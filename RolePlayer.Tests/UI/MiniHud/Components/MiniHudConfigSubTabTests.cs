namespace RolePlayer.Tests.UI.MiniHud.Components;

using NSubstitute;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.MiniHud.Components;
using RolePlayer.UI.MiniHud.Contracts;
using Xunit;

public class MiniHudConfigSubTabTests {
    [Fact]
    public void Properties_ExposeLocalizedTabNameAndExpectedSortOrder() {
        var presenter = Substitute.For<IMiniHudPresenter>();
        var localization = Substitute.For<ILocalizationService>();
        localization.Translate("minihud_config_tab").Returns("Mini-HUD");

        var subTab = new MiniHudConfigSubTab(presenter, localization);

        Assert.Equal("Mini-HUD", subTab.TabName);
        Assert.Equal(25, subTab.SortOrder);
    }
}