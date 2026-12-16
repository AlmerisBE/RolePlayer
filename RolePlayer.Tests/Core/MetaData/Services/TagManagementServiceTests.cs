namespace RolePlayer.Tests.Core.MetaData.Services;

using NSubstitute;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.MetaData.Services;
using System;
using System.Collections.Generic;
using Xunit;

public class TagManagementServiceTests {
    [Fact]
    public void RenameGlobalTag_UpdatesTagAcrossAllCollectionsIncludingFiltersAndHotbars() {
        var mockContextService = Substitute.For<IContextManagementService>();
        var mockConfigService = Substitute.For<IConfigurationService>();

        var context = new EmoteContext();
        context.AvailableTags.Add("OldTag");
        context.EmoteTags[1] = new HashSet<string> { "OldTag", "OtherTag" };
        context.SelectedTags.Add("OldTag");

        var macroId = Guid.NewGuid();
        context.MacroTags[macroId] = new HashSet<string> { "OldTag" };

        var hotbar = new HotbarConfig();
        hotbar.SelectedTags.Add("OldTag");
        context.Hotbars.Add(hotbar);

        mockContextService.GetCurrentContext().Returns(context);

        var service = new TagManagementService(mockContextService, mockConfigService);
        service.RenameGlobalTag("OldTag", "NewTag");

        Assert.DoesNotContain("OldTag", context.AvailableTags);
        Assert.Contains("NewTag", context.AvailableTags);
        Assert.Contains("NewTag", context.EmoteTags[1]);
        Assert.Contains("NewTag", context.MacroTags[macroId]);
        Assert.Contains("NewTag", context.SelectedTags);
        Assert.Contains("NewTag", hotbar.SelectedTags);
        mockContextService.Received(1).NotifyHotbarsChanged();
        mockConfigService.Received(1).Save();
    }

    [Fact]
    public void AddTagToEmote_CreatesHashSetIfMissingAndPreventsCaseInsensitiveDuplicates() {
        var mockContextService = Substitute.For<IContextManagementService>();
        var mockConfigService = Substitute.For<IConfigurationService>();
        var context = new EmoteContext();

        mockContextService.GetCurrentContext().Returns(context);

        var service = new TagManagementService(mockContextService, mockConfigService);

        service.AddTagToEmote(99, "Smile");
        service.AddTagToEmote(99, "smile");

        Assert.Single(context.EmoteTags[99]);
        mockConfigService.Received(1).Save();
    }

    [Fact]
    public void DeleteGlobalTag_RemovesTagFromAllCollections() {
        var mockContextService = Substitute.For<IContextManagementService>();
        var mockConfigService = Substitute.For<IConfigurationService>();

        var context = new EmoteContext();
        context.AvailableTags.Add("ToTrash");
        context.SelectedTags.Add("ToTrash");
        context.EmoteTags[1] = new HashSet<string> { "ToTrash", "KeepMe" };

        mockContextService.GetCurrentContext().Returns(context);

        var service = new TagManagementService(mockContextService, mockConfigService);
        service.DeleteGlobalTag("ToTrash");

        Assert.DoesNotContain("ToTrash", context.AvailableTags);
        Assert.DoesNotContain("ToTrash", context.SelectedTags);
        Assert.DoesNotContain("ToTrash", context.EmoteTags[1]);
        Assert.Contains("KeepMe", context.EmoteTags[1]);
        mockConfigService.Received(1).Save();
    }
}