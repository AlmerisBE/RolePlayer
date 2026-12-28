namespace RolePlayer.Core.GameEngine.Models;

using System;

public enum GameMessageLanguage {
    English,
    French,
    German,
    Japanese
}

public static class GameMessageLanguageExtensions {
    public static readonly GameMessageLanguage[] All = {
        GameMessageLanguage.English,
        GameMessageLanguage.French,
        GameMessageLanguage.German,
        GameMessageLanguage.Japanese
    };

    public static string ToCode(this GameMessageLanguage language) => language switch {
        GameMessageLanguage.French => "fr",
        GameMessageLanguage.German => "de",
        GameMessageLanguage.Japanese => "ja",
        _ => "en"
    };

    public static string ToDisplayName(this GameMessageLanguage language) => language switch {
        GameMessageLanguage.French => "Français",
        GameMessageLanguage.German => "Deutsch",
        GameMessageLanguage.Japanese => "日本語",
        _ => "English"
    };

    public static GameMessageLanguage Parse(string? code) {
        if (string.IsNullOrWhiteSpace(code)) return GameMessageLanguage.English;

        return code.Trim().ToLowerInvariant() switch {
            "fr" or "french" or "français" or "francais" => GameMessageLanguage.French,
            "de" or "german" or "deutsch" => GameMessageLanguage.German,
            "ja" or "jp" or "japanese" or "日本語" => GameMessageLanguage.Japanese,
            _ => GameMessageLanguage.English
        };
    }
}
