namespace RolePlayer.Core.Emotes;

using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Services;
using RolePlayer.Core.Framework;

public class EmotesFeature : IFeatureModule {
    public void RegisterServices(IServiceCollection services) {
        services.AddSingleton<IEmoteCache, EmoteCacheService>();
        services.AddSingleton<IActiveEmoteTracker, ActiveEmoteTrackerService>();
        services.AddSingleton<ITargetEmoteTracker, TargetEmoteTrackerService>();
    }
}