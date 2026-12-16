namespace RolePlayer.API.FFXIVCollect;

using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.API.FFXIVCollect.Providers;
using RolePlayer.API.GameData.Providers;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Framework;
using RolePlayer.Core.Logging.Contracts;

public class FFXIVCollectFeature : IFeatureModule {
    public void RegisterServices(IServiceCollection services) {
        services.AddSingleton<IUnlockSourceProvider>(sp => new FFXIVCollectUnlockSourceProvider(
            sp.GetRequiredService<LuminaUnlockSourceProvider>(),
            sp.GetRequiredService<IClientState>(),
            sp.GetRequiredService<ILoggerService>()));
    }
}