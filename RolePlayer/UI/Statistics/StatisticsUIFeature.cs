namespace RolePlayer.UI.Statistics;

using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.Framework;
using RolePlayer.UI.Command.Contracts;
using RolePlayer.UI.EmoteBrowser.Contracts;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.Statistics.Commands;
using RolePlayer.UI.Statistics.Contracts;
using RolePlayer.UI.Statistics.Presenters;
using RolePlayer.UI.Statistics.Providers;
using RolePlayer.UI.Statistics.Tabs;

public class StatisticsUIFeature : IFeatureModule {
    public void RegisterServices(IServiceCollection services) {
        services.AddSingleton<ILocalizationProvider, StatisticsLocalizationProvider>();
        services.AddSingleton<IStatisticsPresenter, StatisticsPresenter>();
        services.AddSingleton<IEmoteBrowserTab, StatisticsTab>();
        services.AddSingleton<ICommand, StatisticsCommand>();
    }
}