namespace RolePlayer.Tests.API.GameData.Providers;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.API.GameData.Providers;
using RolePlayer.Core.Emotes.Contracts;
using Xunit;

public class LuminaEmoteProviderTests {
    [Fact]
    public void GetBaseEmotes_WhenEmoteSheetIsNull_ReturnsEmptyCollection() {
        var mockDataManager = Substitute.For<IDataManager>();
        var mockUnlockSourceProvider = Substitute.For<IUnlockSourceProvider>();

        var provider = new LuminaEmoteProvider(mockDataManager, mockUnlockSourceProvider);
        var result = provider.GetBaseEmotes();

        Assert.NotNull(result);
        Assert.Empty(result);
    }
}