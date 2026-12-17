namespace RolePlayer.UI.MiniHud;

using Dalamud.Interface.Windowing;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.Framework;
using RolePlayer.UI.Command.Contracts;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.MainWindow.Contracts;
using RolePlayer.UI.MiniHud.Commands;
using RolePlayer.UI.MiniHud.Components;
using RolePlayer.UI.MiniHud.Contracts;
using RolePlayer.UI.MiniHud.Presenters;
using RolePlayer.UI.MiniHud.Providers;
using RolePlayer.UI.MiniHud.Services;
using RolePlayer.UI.MiniHud.Widgets;
using RolePlayer.UI.MiniHud.Windows;

public class MiniHudFeature : IFeatureModule {
    public void RegisterServices(IServiceCollection services) {
        services.AddSingleton<ILocalizationProvider, MiniHudLocalizationProvider>();
        services.AddSingleton<IMiniHudVisibilityService, MiniHudVisibilityService>();

        services.AddSingleton<IHudWidget, ActiveEmoteHudWidget>();
        services.AddSingleton<IHudWidget, TargetEmoteHudWidget>();
        services.AddSingleton<IHudWidget, DeathRollHudWidget>();

        services.AddSingleton<MiniHudPresenter>();
        services.AddSingleton<IMiniHudPresenter>(p => p.GetRequiredService<MiniHudPresenter>());
        services.AddSingleton<IMiniHudToggle>(p => p.GetRequiredService<MiniHudPresenter>());

        services.AddSingleton<IConfigSubTab, MiniHudConfigSubTab>();
        services.AddSingleton<ICommand, MiniHudCommand>();
        services.AddSingleton<ICommand, DeathRollCommand>();

        services.AddSingleton<MiniHudWindow>();
        services.AddSingleton<Window>(p => p.GetRequiredService<MiniHudWindow>());
    }
}