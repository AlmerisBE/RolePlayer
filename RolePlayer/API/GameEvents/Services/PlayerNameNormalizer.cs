namespace RolePlayer.API.GameEvents.Services;

using RolePlayer.API.GameEvents.Contracts;
using System.Text.RegularExpressions;

public partial class PlayerNameNormalizer : IPlayerNameNormalizer {
    [GeneratedRegex(@"^[^\p{L}]+", RegexOptions.CultureInvariant)]
    private static partial Regex LeadingNonLetterRegex();

    public string Normalize(string name) {
        if (string.IsNullOrWhiteSpace(name)) return string.Empty;

        // Replace the native cross-world icon with the standard @ separator
        string cleanName = name.Replace('\uE05D', '@');

        // Invoke regex replacement only when leading non-letter symbols or spaces exist
        if (cleanName.Length > 0 && !char.IsLetter(cleanName[0]))
            cleanName = LeadingNonLetterRegex().Replace(cleanName, string.Empty);

        return cleanName.Trim();
    }
}