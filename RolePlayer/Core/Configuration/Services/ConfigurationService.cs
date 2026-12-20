namespace RolePlayer.Core.Configuration.Services;

using Dalamud.Game.ClientState.Conditions;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using Microsoft.Extensions.DependencyInjection;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Generic;

public class ConfigurationService : IConfigurationService, IDisposable {
    private IDalamudPluginInterface pluginInterface;
    private IObjectTable objectTable;
    private IFramework framework;
    private ICondition condition;
    private ILoggerService? logger;
    private Func<IPlayerCharacter, uint> worldIdResolver;

    private PluginConfiguration config;
    private CharacterProfile defaultProfile = new();
    private string currentProfileId = string.Empty;
    private string currentCharacterName = string.Empty;
    private ulong currentCharacterId = 0;

    private nint lastPlayerAddress = nint.Zero;
    private ulong lastEntityKey = 0;
    private uint lastWorldId = 0;

    public event Action? ProfileLoaded;

    [ActivatorUtilitiesConstructor]
    public ConfigurationService(
        IDalamudPluginInterface pluginInterface,
        IObjectTable objectTable,
        IFramework framework,
        ICondition condition,
        ILoggerService logger)
        : this(pluginInterface, objectTable, framework, condition, p => p.HomeWorld.RowId, logger) { }

    public ConfigurationService(
        IDalamudPluginInterface pluginInterface,
        IObjectTable objectTable,
        IFramework framework,
        ICondition condition)
        : this(pluginInterface, objectTable, framework, condition, p => p.HomeWorld.RowId, null) { }

    public ConfigurationService(
        IDalamudPluginInterface pluginInterface,
        IObjectTable objectTable,
        IFramework framework,
        ICondition condition,
        Func<IPlayerCharacter, uint> worldIdResolver,
        ILoggerService? logger = null) {

        this.pluginInterface = pluginInterface;
        this.objectTable = objectTable;
        this.framework = framework;
        this.condition = condition;
        this.worldIdResolver = worldIdResolver;
        this.logger = logger;

        this.config = this.pluginInterface.GetPluginConfig() as PluginConfiguration ?? new PluginConfiguration();
        if (this.config.Profiles == null) this.config.Profiles = new Dictionary<string, CharacterProfile>();

        this.framework.Update += this.OnFrameworkUpdate;
    }

    private void OnFrameworkUpdate(IFramework fw) {
        bool isLoading = this.condition[ConditionFlag.BetweenAreas] || this.condition[ConditionFlag.BetweenAreas51];
        if (isLoading) return;

        try {
            var localPlayer = this.objectTable.LocalPlayer;
            if (localPlayer == null) {
                this.ResetActiveIdentity();
                return;
            }

            nint address = localPlayer.Address;
            ulong entityKey = localPlayer.GameObjectId != 0 ? localPlayer.GameObjectId : localPlayer.EntityId;
            uint worldId = this.worldIdResolver(localPlayer);
            if (worldId == 0) return;

            if (!string.IsNullOrEmpty(this.currentProfileId) &&
                address == this.lastPlayerAddress &&
                entityKey == this.lastEntityKey &&
                worldId == this.lastWorldId) {
                return;
            }

            if (localPlayer.Name == null) {
                this.ResetActiveIdentity();
                return;
            }

            var name = localPlayer.Name.TextValue;
            if (string.IsNullOrEmpty(name)) return;

            this.lastPlayerAddress = address;
            this.lastEntityKey = entityKey;
            this.lastWorldId = worldId;
            this.currentCharacterName = name;
            this.currentCharacterId = entityKey;

            var profileId = $"{name}@{worldId}";
            if (this.currentProfileId != profileId) {
                this.currentProfileId = profileId;
                this.ProfileLoaded?.Invoke();
            }
        }
        catch (Exception ex) {
            this.logger?.Verbose($"[ConfigurationService] Failed to resolve local player identity: {ex.Message}");
            this.ResetActiveIdentity();
        }
    }

    private void ResetActiveIdentity() {
        this.lastPlayerAddress = nint.Zero;
        this.lastEntityKey = 0;
        this.lastWorldId = 0;
        this.currentCharacterName = string.Empty;
        this.currentCharacterId = 0;

        if (this.currentProfileId != string.Empty) {
            this.currentProfileId = string.Empty;
            this.ProfileLoaded?.Invoke();
        }
    }

    public PluginConfiguration GetConfig() => this.config;

    public CharacterProfile GetCurrentProfile() {
        if (string.IsNullOrEmpty(this.currentProfileId)) return this.defaultProfile;

        if (!this.config.Profiles.TryGetValue(this.currentProfileId, out var profile)) {
            profile = new CharacterProfile {
                CharacterId = this.currentCharacterId,
                CharacterName = this.currentCharacterName
            };
            this.config.Profiles[this.currentProfileId] = profile;
            this.Save();
        }
        else if (string.IsNullOrEmpty(profile.CharacterName) && !string.IsNullOrEmpty(this.currentCharacterName)) {
            profile.CharacterName = this.currentCharacterName;
            profile.CharacterId = this.currentCharacterId;
        }

        return profile;
    }

    public void Save() => this.pluginInterface.SavePluginConfig(this.config);

    public void Dispose() {
        this.framework.Update -= this.OnFrameworkUpdate;
    }
}