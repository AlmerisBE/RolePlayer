namespace RolePlayer.Tests.API.GameData.Providers;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.API.GameData.Providers;
using RolePlayer.Core.Logging.Contracts;
using System.Linq;
using Xunit;

public class LuminaDicePatternProviderTests {
    [Theory]
    [InlineData("Lancer de dé ! 69", true)]
    [InlineData("Random! (1-100) 42", true)]
    [InlineData("Vous jetez les dés et obtenez 88 !", true)]
    [InlineData("You roll a 12 (out of 20).", true)]
    [InlineData("Hello tavern!", false)]
    public void GetLocalizedDicePatterns_WhenSheetsAreNull_ReturnsWorkingSourceGeneratedFallbacks(string message, bool expectedMatch) {
        var dataManager = Substitute.For<IDataManager>();
        var logger = Substitute.For<ILoggerService>();

        var provider = new LuminaDicePatternProvider(dataManager, logger);
        var patterns = provider.GetLocalizedDicePatterns();

        bool matched = patterns.Any(p => p.IsMatch(message));

        Assert.Equal(expectedMatch, matched);
    }
}