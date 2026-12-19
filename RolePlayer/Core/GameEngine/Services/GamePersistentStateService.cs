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
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };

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

        string trimmedKey = key.Trim();
        string normalizedValue = value ?? string.Empty;

        lock (this.syncLock) {
            this.EnsureLoaded();
            if (this.store.TryGetValue(trimmedKey, out var existing) && string.Equals(existing, normalizedValue, StringComparison.Ordinal)) return;

            this.store[trimmedKey] = normalizedValue;
            this.PersistToDisk();
        }
    }

    private void EnsureLoaded() {
        if (this.isLoaded) return;
        this.isLoaded = true;

        string targetPath = this.StorageFilePath;
        string tempPath = $"{targetPath}.tmp";

        if (this.TryLoadFromFile(targetPath)) return;
        if (!this.TryLoadFromFile(tempPath)) return;

        try {
            File.Move(tempPath, targetPath, overwrite: true);
        }
        catch (Exception ex) {
            this.logger.Warning($"[GamePersistentStateService] Recovered state from temporary file but could not promote it: {ex.Message}");
        }
    }

    private bool TryLoadFromFile(string filePath) {
        if (!File.Exists(filePath)) return false;

        try {
            string json = File.ReadAllText(filePath);
            if (string.IsNullOrWhiteSpace(json)) return false;

            var loaded = JsonSerializer.Deserialize<Dictionary<string, string>>(json, SerializerOptions);
            if (loaded == null) return false;

            this.store = new Dictionary<string, string>(loaded, StringComparer.OrdinalIgnoreCase);
            return true;
        }
        catch (Exception ex) {
            this.logger.Error(ex, $"[GamePersistentStateService] Failed to load persistent game variables from '{filePath}'.");
            return false;
        }
    }

    private void PersistToDisk() {
        string targetPath = this.StorageFilePath;
        string tempPath = $"{targetPath}.tmp";

        try {
            string? directory = Path.GetDirectoryName(targetPath);
            if (!string.IsNullOrEmpty(directory) && !Directory.Exists(directory)) Directory.CreateDirectory(directory);

            string json = JsonSerializer.Serialize(this.store, SerializerOptions);
            File.WriteAllText(tempPath, json);
            File.Move(tempPath, targetPath, overwrite: true);
        }
        catch (Exception ex) {
            this.logger.Error(ex, "[GamePersistentStateService] Failed to save persistent game variables.");
            TryDeleteFileQuietly(tempPath);
        }
    }

    private static void TryDeleteFileQuietly(string filePath) {
        try {
            if (File.Exists(filePath)) File.Delete(filePath);
        }
        catch { }
    }
}