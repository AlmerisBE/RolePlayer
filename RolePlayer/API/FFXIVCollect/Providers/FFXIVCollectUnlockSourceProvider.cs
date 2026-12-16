namespace RolePlayer.API.FFXIVCollect.Providers;

using Dalamud.Game;
using Dalamud.Plugin.Services;
using RolePlayer.API.FFXIVCollect.Models;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Logging.Contracts;
using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

public class FFXIVCollectUnlockSourceProvider : IUnlockSourceProvider, IDisposable {
    private IUnlockSourceProvider fallbackProvider;
    private IClientState clientState;
    private ILoggerService logger;
    private HttpClient httpClient;
    private bool ownsHttpClient;
    private CancellationTokenSource cts = new();

    private ConcurrentDictionary<uint, string> externalCache = new();
    private volatile bool isReady;
    private Task initializationTask;

    public Task InitializationTask => this.initializationTask;
    public event Action? SourcesUpdated;

    private bool isDisposed = false;

    public FFXIVCollectUnlockSourceProvider(
        IUnlockSourceProvider fallbackProvider,
        IClientState clientState,
        ILoggerService logger,
        HttpClient? httpClient = null) {

        this.fallbackProvider = fallbackProvider;
        this.clientState = clientState;
        this.logger = logger;
        this.ownsHttpClient = httpClient == null;
        this.httpClient = httpClient ?? new HttpClient();
        this.isReady = false;

        string langCode = this.clientState.ClientLanguage switch {
            ClientLanguage.French => "fr",
            ClientLanguage.German => "de",
            ClientLanguage.Japanese => "ja",
            _ => "en"
        };

        var token = this.cts.Token;
        this.initializationTask = Task.Run(() => this.FetchExternalDataAsync(langCode, token), token);
    }

    private async Task FetchExternalDataAsync(string language, CancellationToken cancellationToken) {
        try {
            var response = await this.httpClient.GetAsync($"https://ffxivcollect.com/api/emotes?language={language}", cancellationToken);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync(cancellationToken);
            var data = JsonSerializer.Deserialize<FFXIVCollectResponse>(json);

            if (data?.Results == null || cancellationToken.IsCancellationRequested) return;

            foreach (var emote in data.Results) {
                if (emote.Sources == null || emote.Sources.Count == 0) continue;

                var sourcesText = string.Join(" / ", emote.Sources.Select(s => s.Text).Where(t => !string.IsNullOrEmpty(t)));
                if (!string.IsNullOrEmpty(sourcesText)) this.externalCache[emote.Id] = sourcesText;
            }

            if (cancellationToken.IsCancellationRequested) return;

            this.isReady = true;
            this.logger.Info($"Successfully cached localized emote sources from FFXIV Collect API ({language}).");
            this.SourcesUpdated?.Invoke();
        }
        catch (OperationCanceledException) {
            // Expected during plugin disposal
        }
        catch (Exception ex) {
            this.logger.Error(ex, "Failed to retrieve emote sources from FFXIV Collect API. Falling back to Lumina data entirely.");
        }
    }

    public string GetUnlockSource(uint emoteId) {
        if (this.isReady && this.externalCache.TryGetValue(emoteId, out var externalSource)) return externalSource;

        return this.fallbackProvider.GetUnlockSource(emoteId);
    }

    public void Dispose() {
        if (this.isDisposed) return;
        this.isDisposed = true;

        this.cts.Cancel();
        this.cts.Dispose();
        if (this.ownsHttpClient) this.httpClient.Dispose();
    }
}