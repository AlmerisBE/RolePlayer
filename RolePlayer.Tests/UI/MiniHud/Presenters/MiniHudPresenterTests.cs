namespace RolePlayer.Tests.UI.MiniHud.Presenters;

using NSubstitute;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.UI.MiniHud.Contracts;
using RolePlayer.UI.MiniHud.Presenters;
using Xunit;

public class MiniHudPresenterTests {
    private MiniHudPresenter CreatePresenter(
        out IConfigurationService configService,
        out IMiniHudVisibilityService visibilityService,
        out IHudWidget widget,
        out PluginConfiguration pluginConfig) {

        configService = Substitute.For<IConfigurationService>();
        visibilityService = Substitute.For<IMiniHudVisibilityService>();
        widget = Substitute.For<IHudWidget>();

        widget.WidgetId.Returns("active_emote");
        widget.SortOrder.Returns(10);

        pluginConfig = new PluginConfiguration();
        configService.GetConfig().Returns(pluginConfig);

        return new MiniHudPresenter(configService, visibilityService, new[] { widget });
    }

    [Fact]
    public void ShouldDisplayHud_HandlesIdleAutoHideAndUnlockPositioningMode() {
        var presenter = this.CreatePresenter(out _, out var visibility, out var widget, out var config);
        visibility.ShouldHide(Arg.Any<MiniHudConfig>()).Returns(false);

        config.MiniHud.IsVisible = true;
        config.MiniHud.HideWhenIdle = true;
        config.MiniHud.IsLocked = false;
        widget.HasActiveContent.Returns(false);

        // Unlocked HUD remains visible when idle so the player can drag and position it
        Assert.True(presenter.ShouldDisplayHud());

        // Locked HUD hides when idle and no widget has active content
        presenter.SetLock(true);
        Assert.False(presenter.ShouldDisplayHud());

        // Locked HUD appears immediately when an emote starts
        widget.HasActiveContent.Returns(true);
        Assert.True(presenter.ShouldDisplayHud());

        // Disabled master switch hides HUD regardless of active content
        presenter.SetVisibility(false);
        Assert.False(presenter.ShouldDisplayHud());
    }

    [Fact]
    public void Setters_ClampAppearanceValuesToggleWidgetsAndPersistConfiguration() {
        var presenter = this.CreatePresenter(out var configService, out _, out var widget, out _);

        presenter.SetScale(3.0f);
        Assert.Equal(1.5f, presenter.Config.Scale);

        presenter.SetBackgroundAlpha(-0.5f);
        Assert.Equal(0.0f, presenter.Config.BackgroundAlpha);

        presenter.SetWidgetEnabled(widget.WidgetId, false);
        Assert.False(presenter.IsWidgetEnabled(widget.WidgetId));

        presenter.SetWidgetEnabled(widget.WidgetId, true);
        Assert.True(presenter.IsWidgetEnabled(widget.WidgetId));

        configService.Received(4).Save();
    }

    [Fact]
    public void ShouldRenderWidget_RespectsPerWidgetAutoHideWhenLocked() {
        var configService = Substitute.For<IConfigurationService>();
        var visibility = Substitute.For<IMiniHudVisibilityService>();
        var deathRollWidget = Substitute.For<IHudWidget>();

        var pluginConfig = new PluginConfiguration();
        pluginConfig.MiniHud.IsVisible = true;
        pluginConfig.MiniHud.IsLocked = true;
        pluginConfig.MiniHud.HideWhenIdle = false;
        configService.GetConfig().Returns(pluginConfig);
        visibility.ShouldHide(Arg.Any<MiniHudConfig>()).Returns(false);

        deathRollWidget.WidgetId.Returns("death_roll");
        deathRollWidget.AutoHideWhenIdle.Returns(true);
        deathRollWidget.HasActiveContent.Returns(false);

        var presenter = new MiniHudPresenter(configService, visibility, new[] { deathRollWidget });

        // Locked + AutoHideWhenIdle + no active roll -> hidden
        Assert.False(presenter.ShouldRenderWidget(deathRollWidget));

        // Active roll arrives -> rendered immediately
        deathRollWidget.HasActiveContent.Returns(true);
        Assert.True(presenter.ShouldRenderWidget(deathRollWidget));
    }
}