namespace RolePlayer.Tests.UI.EmoteBrowser.Presenters;

using NSubstitute;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.Core.Emotes.Models;
using RolePlayer.Core.MetaData.Contracts;
using RolePlayer.UI.EmoteBrowser.Contracts;
using RolePlayer.UI.EmoteBrowser.Presenters;
using RolePlayer.UI.EmoteBrowser.Services;
using RolePlayer.UI.Localization.Contracts;
using System.Collections.Generic;
using Xunit;

public class EmoteBrowserPresenterTests {
    private IEmoteCache emoteCache;
    private IContextManagementService contextService;
    private IGroupManagementService groupService;
    private ITagManagementService tagService;
    private ILocalizationService localization;
    private IEmoteSelectionState selectionState;

    public EmoteBrowserPresenterTests() {
        this.emoteCache = Substitute.For<IEmoteCache>();
        this.contextService = Substitute.For<IContextManagementService>();
        this.groupService = Substitute.For<IGroupManagementService>();
        this.tagService = Substitute.For<ITagManagementService>();
        this.localization = Substitute.For<ILocalizationService>();
        this.selectionState = new EmoteSelectionState();

        this.contextService.GetCurrentContext().Returns(new EmoteContext());
        this.localization.Translate(Arg.Any<string>()).Returns(x => x.Arg<string>());
    }

    private EmoteBrowserPresenter CreatePresenter() {
        return new EmoteBrowserPresenter(
            this.emoteCache,
            this.contextService,
            this.groupService,
            this.tagService,
            this.localization,
            this.selectionState);
    }

    [Fact]
    public void ApplyFilters_SortsEmotesByNameAndOrdersGroups_WhenSortColumnIsSet() {
        using var presenter = this.CreatePresenter();

        var emotes = new List<EnrichedEmote> {
            new EnrichedEmote { Id = 1, Name = "Zeta", Category = "Special", IsUnlocked = true },
            new EnrichedEmote { Id = 2, Name = "Alpha", Category = "Expressions", IsUnlocked = true },
            new EnrichedEmote { Id = 3, Name = "Beta", Category = "Expressions", IsUnlocked = true }
        };

        this.emoteCache.IsReady.Returns(true);
        this.emoteCache.GetCachedEmotes().Returns(emotes);

        presenter.Refresh();
        presenter.SetSort(1, false);

        Assert.Equal(2, presenter.OrderedGroups.Count);
        Assert.Equal("Expressions", presenter.OrderedGroups[0].Key);
        Assert.Equal("Special", presenter.OrderedGroups[1].Key);

        var list = presenter.GroupedEmotes["Expressions"];
        Assert.Equal(2, list.Count);
        Assert.Equal("Alpha", list[0].Name);
        Assert.Equal("Beta", list[1].Name);
    }

    [Fact]
    public void SearchQuery_MatchesPenumbraModNameAndCustomTags() {
        using var presenter = this.CreatePresenter();

        var emotes = new List<EnrichedEmote> {
            new EnrichedEmote { Id = 1, Name = "Dance", Category = "General", IsUnlocked = true, IsModded = true, ModName = "Cyber Club Pack" },
            new EnrichedEmote { Id = 2, Name = "Bow", Category = "General", IsUnlocked = true }
        };

        this.tagService.GetTagsForEmote(2).Returns(new[] { "TavernGreeting" });
        this.emoteCache.IsReady.Returns(true);
        this.emoteCache.GetCachedEmotes().Returns(emotes);

        presenter.Refresh();

        presenter.SearchQuery = "cyber club";
        Assert.Single(presenter.GroupedEmotes["General"]);
        Assert.Equal(1u, presenter.GroupedEmotes["General"][0].Id);

        presenter.SearchQuery = "taverngreeting";
        Assert.Single(presenter.GroupedEmotes["General"]);
        Assert.Equal(2u, presenter.GroupedEmotes["General"][0].Id);
    }

    [Fact]
    public void Refresh_UpdatesSelectedEmoteInstanceWithLatestCachedModData() {
        using var presenter = this.CreatePresenter();

        var staleSelected = new EnrichedEmote { Id = 10, Name = "Wave", ModName = string.Empty };
        this.selectionState.SelectedEmote = staleSelected;

        var refreshedInstance = new EnrichedEmote { Id = 10, Name = "Wave", IsModded = true, ModName = "Updated Wave Mod" };
        this.emoteCache.IsReady.Returns(true);
        this.emoteCache.GetCachedEmotes().Returns(new List<EnrichedEmote> { refreshedInstance });

        presenter.Refresh();

        Assert.Same(refreshedInstance, this.selectionState.SelectedEmote);
        Assert.Equal("Updated Wave Mod", this.selectionState.SelectedEmote!.ModName);
    }
}