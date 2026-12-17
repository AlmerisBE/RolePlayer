namespace RolePlayer.Tests.Core.GameEngine.Services;

using RolePlayer.Core.GameEngine.Services;
using Xunit;

public class BetAmountParserTests {
    private BetAmountParser parser = new();

    [Theory]
    [InlineData("50000", 50_000L)]
    [InlineData("50,000", 50_000L)]
    [InlineData("50 000", 50_000L)]
    [InlineData("50k", 50_000L)]
    [InlineData("50K", 50_000L)]
    [InlineData("50kg", 50_000L)]
    [InlineData("100k gil", 100_000L)]
    [InlineData("1.5m", 1_500_000L)]
    [InlineData("2,5M", 2_500_000L)]
    public void TryParse_WithValidGilFormats_ReturnsExpectedLongAmount(string input, long expected) {
        bool result = this.parser.TryParse(input, out long amount);

        Assert.True(result);
        Assert.Equal(expected, amount);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("0")]
    [InlineData("-50k")]
    [InlineData("rouge")]
    [InlineData("king")]
    [InlineData("999999999m")]
    public void TryParse_WithInvalidOrNonPositiveInput_ReturnsFalse(string input) {
        bool result = this.parser.TryParse(input, out _);

        Assert.False(result);
    }

    [Fact]
    public void Format_FormatsWithInvariantThousandSeparators() {
        Assert.Equal("1,250,000", this.parser.Format(1_250_000L));
    }
}