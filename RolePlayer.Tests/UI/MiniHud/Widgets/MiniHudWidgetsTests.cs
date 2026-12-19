namespace RolePlayer.Tests.UI.MiniHud.Widgets;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.DeathRoll.Contracts;
using RolePlayer.Core.DeathRoll.Models;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.MiniHud.Widgets;
using System;
using Xunit;

public class MiniHudWidgetsTests {
    [Fact]
    public void ActiveEmoteHudWidget_ReflectsTrackerContentAndExpectedMetadata() {
        var tracker = Substitute.For<IActiveEmoteTracker>();
        var configService = Substitute.For<IConfigurationService>();
        var executionService = Substitute.For<IEmoteExecutionService>();
        var textureProvider = Substitute.For<ITextureProvider>();
        var clientState = Substitute.For<IClientState>();
        var localization = Substitute.For<ILocalizationService>();

        var widget = new ActiveEmoteHudWidget(tracker, configService, executionService, textureProvider, clientState, localization);

        Assert.Equal("active_emote", widget.WidgetId);
        Assert.Equal(10, widget.SortOrder);
        Assert.False(widget.AutoHideWhenIdle);
        Assert.False(widget.HasActiveContent);

        tracker.CurrentEmote.Returns(new ActiveEmoteSnapshot { EmoteId = 16, Name = "Wave", StartedAtUtc = DateTime.UtcNow });
        Assert.True(widget.HasActiveContent);
    }

    [Fact]
    public void TargetEmoteHudWidget_ReportsActiveContentOnlyWhenTargetPlaysNonZeroEmote() {
        var tracker = Substitute.For<ITargetEmoteTracker>();
        var configService = Substitute.For<IConfigurationService>();
        var executionService = Substitute.For<IEmoteExecutionService>();
        var textureProvider = Substitute.For<ITextureProvider>();
        var clientState = Substitute.For<IClientState>();
        var localization = Substitute.For<ILocalizationService>();

        var widget = new TargetEmoteHudWidget(tracker, configService, executionService, textureProvider, clientState, localization);

        Assert.Equal("target_emote", widget.WidgetId);
        Assert.Equal(20, widget.SortOrder);
        Assert.False(widget.HasActiveContent);

        tracker.CurrentTarget.Returns(new TargetEmoteSnapshot { TargetName = "Ysaline", EmoteId = 0 });
        Assert.False(widget.HasActiveContent);

        tracker.CurrentTarget.Returns(new TargetEmoteSnapshot { TargetName = "Ysaline", EmoteId = 55, EmoteName = "Dance" });
        Assert.True(widget.HasActiveContent);
    }

    [Fact]
    public void DeathRollHudWidget_ReflectsSessionActivityAndAutoHideConfiguration() {
        var deathRollService = Substitute.For<IDeathRollService>();
        var configService = Substitute.For<IConfigurationService>();
        var localization = Substitute.For<ILocalizationService>();

        var pluginConfig = new PluginConfiguration();
        pluginConfig.MiniHud.HideDeathRollWhenIdle = true;
        configService.GetConfig().Returns(pluginConfig);

        var widget = new DeathRollHudWidget(deathRollService, configService, localization);

        Assert.Equal("death_roll", widget.WidgetId);
        Assert.Equal(30, widget.SortOrder);
        Assert.True(widget.AutoHideWhenIdle);
        Assert.False(widget.HasActiveContent);

        deathRollService.CurrentState.Returns(new DeathRollSnapshot { LastRoll = 500, CurrentMaxRoll = 999, NextRollLimit = 500, TurnCount = 1 });
        Assert.True(widget.HasActiveContent);
    }
}