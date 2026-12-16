namespace RolePlayer.Tests.API.GameEvents.Services;

using RolePlayer.API.GameEvents.Services;
using Xunit;

public class PlayerNameNormalizerTests {
    private PlayerNameNormalizer normalizer = new();

    [Theory]
    [InlineData("Ysaline Sylv'anir", "Ysaline Sylv'anir")]
    [InlineData("Ysaline Sylv'anir@Moogle", "Ysaline Sylv'anir@Moogle")]
    [InlineData("Ysaline Sylv'anir\uE05DMoogle", "Ysaline Sylv'anir@Moogle")]
    [InlineData("\uE05DYsaline Sylv'anir@Cerberus", "Ysaline Sylv'anir@Cerberus")]
    [InlineData("  ★ Ysaline Sylv'anir@Phoenix  ", "Ysaline Sylv'anir@Phoenix")]
    [InlineData("★★★", "")]
    [InlineData("", "")]
    [InlineData("   ", "")]
    public void Normalize_PreservesServerAndCleansLeadingSpecialCharacters(string input, string expected) {
        var result = this.normalizer.Normalize(input);

        Assert.Equal(expected, result);
    }
}