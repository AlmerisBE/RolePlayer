namespace RolePlayer.Core.GameEngine.Services;

using Dalamud.Plugin;
using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.Json;

public class GamePersistentStateService : IGamePersistentStateService {
    private IDalamudPluginInterface pluginInterface;
    private ILoggerService logger;

    private readonly object syncLock = new();
    private Dictionary<string, string> store = new(StringComparer.OrdinalIgnoreCase);
    private bool isLoaded = false;

    private string StorageFilePath =>
        Path.Combine(this.pluginInterface.ConfigDirectory.FullName, "Games", "PersistentVariables.json");

    public GamePersistentStateService(IDalamudPluginInterface pluginInterface, ILoggerService logger) {
        this.pluginInterface = pluginInterface;
        this.logger = logger;
    }

    public bool TryGetValue(string key, out string value) {
        value = string.Empty;
        if (string.IsNullOrWhiteSpace(key)) return false;

        lock (this.syncLock) {
            this.EnsureLoaded();
            if (!this.store.TryGetValue(key.Trim(), out var found)) return false;
            value = found;
            return true;
        }
    }

    public long GetLongOrDefault(string key, long defaultValue) {
        if (!this.TryGetValue(key, out string raw)) return defaultValue;
        return long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed)
            ? parsed
            : defaultValue;
    }

    public void SetValue(string key, string value) {
        if (string.IsNullOrWhiteSpace(key)) return;

        lock (this.syncLock) {
            this.EnsureLoaded();
            this.store[key.Trim()] = value ?? string.Empty;
            this.PersistToDisk();
        }
    }

    private void EnsureLoaded() {
        if (this.isLoaded) return;
        this.isLoaded = true;

        try {
            if (!File.Exists(this.StorageFilePath)) return;

            string json = File.ReadAllText(this.StorageFilePath);
            var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(json);
            if (loaded != null)
                this.store = new Dictionary<string, string>(loaded, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception ex) {
            this.logger.Error(ex, "[GamePersistentStateService] Failed to load persistent game variables.");
        }
    }

    private void PersistToDisk() {
        try {
            string? directory = Path.GetDirectoryName(this.StorageFilePath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory))
                Directory.CreateDirectory(directory);

            string json = JsonSerializer.Serialize(this.store, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(this.StorageFilePath, json);
        }
        catch (Exception ex) {
            this.logger.Error(ex, "[GamePersistentStateService] Failed to save persistent game variables.");
        }
    }
}