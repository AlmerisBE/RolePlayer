namespace RolePlayer.API.GameData.Providers;

using Dalamud.Game;
using Dalamud.Plugin.Services;
using Lumina.Excel.Sheets;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;

public class LuminaEmoteFallbackProvider : IEmoteFallbackProvider {
    private IDataManager dataManager;
    private IUnlockSourceProvider unlockSourceProvider;

    public LuminaEmoteFallbackProvider(IDataManager dataManager, IUnlockSourceProvider unlockSourceProvider) {
        this.dataManager = dataManager;
        this.unlockSourceProvider = unlockSourceProvider;
    }

    public EnrichedEmote? ResolveEmote(uint emoteId) {
        if (emoteId == 0) return null;

        var emoteSheet = this.dataManager.GetExcelSheet<Emote>();
        if (emoteSheet == null) return null;

        var row = emoteSheet.GetRowOrDefault(emoteId);
        if (!row.HasValue) return null;

        string localizedCommand = string.Empty;
        string englishCommand = string.Empty;

        if (row.Value.TextCommand.IsValid) {
            localizedCommand = row.Value.TextCommand.Value.Command.ToString();

            var enCommandSheet = this.dataManager.GetExcelSheet<TextCommand>(ClientLanguage.English);
            if (enCommandSheet != null) {
                var enRow = enCommandSheet.GetRowOrDefault(row.Value.TextCommand.RowId);
                if (enRow.HasValue) englishCommand = enRow.Value.Command.ToString();
            }
        }

        string name = row.Value.Name.ToString();
        if (string.IsNullOrWhiteSpace(name))
            name = !string.IsNullOrWhiteSpace(localizedCommand) ? localizedCommand : $"Emote #{emoteId}";

        return new EnrichedEmote {
            Id = row.Value.RowId,
            Name = name,
            IconId = row.Value.Icon,
            UnlockLink = row.Value.UnlockLink,
            IsUnlockable = row.Value.UnlockLink != 0,
            UnlockRequirement = this.unlockSourceProvider.GetUnlockSource(row.Value.RowId),
            Category = row.Value.EmoteCategory.IsValid ? row.Value.EmoteCategory.Value.Name.ToString() : string.Empty,
            LocalizedCommand = localizedCommand,
            EnglishCommand = englishCommand,
            HasVariations = EmoteVariationRegistry.HasVariations(row.Value.RowId)
        };
    }
}