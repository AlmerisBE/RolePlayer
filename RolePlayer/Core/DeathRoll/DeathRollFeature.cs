namespace RolePlayer.Core.DeathRoll;

using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.DeathRoll.Contracts;
using RolePlayer.Core.DeathRoll.Services;
using RolePlayer.Core.Framework;

public class DeathRollFeature : IFeatureModule {
    public void RegisterServices(IServiceCollection services) {
        services.AddSingleton<IDeathRollService, DeathRollService>();
    }
}