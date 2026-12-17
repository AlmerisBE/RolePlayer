namespace RolePlayer.Core.Statistics;

using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.Framework;
using RolePlayer.Core.Statistics.Contracts;
using RolePlayer.Core.Statistics.Services;

public class EmoteStatisticsFeature : IFeatureModule {
    public void RegisterServices(IServiceCollection services) {
        services.AddSingleton<IEmoteStatisticsService, EmoteStatisticsService>();
    }
}