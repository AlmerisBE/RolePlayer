namespace RolePlayer.Tests.API.GameEvents.Services;

using RolePlayer.API.GameEvents.Services;
using Xunit;

public class DiceRollParserTests {
    [Theory]
    [InlineData("You roll a 42.", 42, 999)]
    [InlineData("You roll a 42 (out of 100).", 42, 100)]
    [InlineData("Du würfelst eine 42 (von 100).", 42, 100)]
    [InlineData("Vous jetez les dés (100) et obtenez 42 !", 42, 100)]
    [InlineData("Bob Dinkleberryは100面ダイスで42を出した。", 42, 100)]
    [InlineData("Bob Dinkleberryはダイスで42を出した。", 42, 999)]
    public void TryParse_WithVariousLanguages_ExtractsCorrectValues(string message, int expectedRoll, int expectedMax) {
        var parser = new DiceRollParser();

        bool result = parser.TryParse(message, out int roll, out int maxRoll);

        Assert.True(result);
        Assert.Equal(expectedRoll, roll);
        Assert.Equal(expectedMax, maxRoll);
    }

    [Theory]
    [InlineData("Lancer de dé ! 69", 69, 999)]
    [InlineData("Lancer d'un dé 89 ! 52", 52, 89)]
    [InlineData("Random! (1-89) 52", 52, 89)]
    public void TryParse_ParsesDiceCommandFormats(string message, int expectedRoll, int expectedMax) {
        var parser = new DiceRollParser();

        bool success = parser.TryParse(message, out int roll, out int maxRoll);

        Assert.True(success);
        Assert.Equal(expectedRoll, roll);
        Assert.Equal(expectedMax, maxRoll);
    }

    [Theory]
    [InlineData("")]
    [InlineData("No numbers here")]
    [InlineData("Overflow 99999999999999999999999")]
    public void TryParse_WithInvalidOrOverflowingInput_ReturnsFalseWithoutThrowing(string message) {
        var parser = new DiceRollParser();

        bool success = parser.TryParse(message, out _, out _);

        Assert.False(success);
    }
}