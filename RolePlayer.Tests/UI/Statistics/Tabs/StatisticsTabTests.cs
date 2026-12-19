namespace RolePlayer.Tests.UI.Statistics.Tabs;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.Statistics.Contracts;
using RolePlayer.UI.Statistics.Tabs;
using System;
using Xunit;

public class StatisticsTabTests {
    [Fact]
    public void MetadataAndDispose_ExposeLocalizedTabAndDisposePresenter() {
        var presenter = Substitute.For<IStatisticsPresenter>();
        var executionService = Substitute.For<IEmoteExecutionService>();
        var textureProvider = Substitute.For<ITextureProvider>();
        var localization = Substitute.For<ILocalizationService>();
        localization.Translate("stats_tab_name").Returns("Statistics");

        var tab = new StatisticsTab(presenter, executionService, textureProvider, localization);

        Assert.Equal("Statistics", tab.TabName);
        Assert.Equal(40, tab.SortOrder);
        Assert.False(tab.IsSidePanelOpen);

        tab.Dispose();
        presenter.Received(1).Dispose();
    }

    [Theory]
    [InlineData(0, 45, "00:45")]
    [InlineData(12, 5, "12:05")]
    [InlineData(65, 30, "1h 05m")]
    [InlineData(150, 0, "2h 30m")]
    public void FormatDuration_FormatsSubHourAndMultiHourDurationsAccurately(int totalMinutes, int seconds, string expected) {
        var duration = TimeSpan.FromMinutes(totalMinutes) + TimeSpan.FromSeconds(seconds);
        Assert.Equal(expected, StatisticsTab.FormatDuration(duration));
    }
}