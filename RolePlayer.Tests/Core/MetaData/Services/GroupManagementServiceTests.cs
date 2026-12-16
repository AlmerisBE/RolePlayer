namespace RolePlayer.Tests.Core.MetaData.Services;

using NSubstitute;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.MetaData.Models;
using RolePlayer.Core.MetaData.Services;
using System;
using System.Linq;
using Xunit;

public class GroupManagementServiceTests {
    [Fact]
    public void CreateGroup_AddsGroupToContext_WhenNameIsValidAndUnique() {
        var mockContextService = Substitute.For<IContextManagementService>();
        var mockConfigService = Substitute.For<IConfigurationService>();
        var context = new EmoteContext();

        mockContextService.GetCurrentContext().Returns(context);

        var service = new GroupManagementService(mockContextService, mockConfigService);
        var newGroup = new EmoteGroup { Name = "Favorites", Description = "My favorite emotes" };

        service.CreateGroup(newGroup);

        Assert.Single(context.EmoteGroups);
        Assert.Equal("Favorites", context.EmoteGroups.First().Name);
        mockConfigService.Received(1).Save();
    }

    [Fact]
    public void CreateGroup_DoesNotAddGroup_WhenNameAlreadyExists() {
        var mockContextService = Substitute.For<IContextManagementService>();
        var mockConfigService = Substitute.For<IConfigurationService>();
        var context = new EmoteContext();
        context.EmoteGroups.Add(new EmoteGroup { Name = "Favorites" });

        mockContextService.GetCurrentContext().Returns(context);

        var service = new GroupManagementService(mockContextService, mockConfigService);
        var newGroup = new EmoteGroup { Name = "favorites" };

        service.CreateGroup(newGroup);

        Assert.Single(context.EmoteGroups);
        mockConfigService.DidNotReceive().Save();
    }

    [Fact]
    public void UpdateGroup_PropagatesRenameAcrossMapsFiltersAndHotbars() {
        var mockContextService = Substitute.For<IContextManagementService>();
        var mockConfigService = Substitute.For<IConfigurationService>();
        var context = new EmoteContext();
        var macroId = Guid.NewGuid();

        context.EmoteGroups.Add(new EmoteGroup { Name = "OldGroup" });
        context.EmoteToGroupMap[42] = "OldGroup";
        context.MacroToGroupMap[macroId] = "OldGroup";
        context.SelectedGroups.Add("OldGroup");

        var hotbar = new HotbarConfig();
        hotbar.SelectedGroups.Add("OldGroup");
        context.Hotbars.Add(hotbar);

        mockContextService.GetCurrentContext().Returns(context);

        var service = new GroupManagementService(mockContextService, mockConfigService);
        service.UpdateGroup("OldGroup", "NewGroup", "Updated");

        Assert.Equal("NewGroup", context.EmoteToGroupMap[42]);
        Assert.Equal("NewGroup", context.MacroToGroupMap[macroId]);
        Assert.Contains("NewGroup", context.SelectedGroups);
        Assert.Contains("NewGroup", hotbar.SelectedGroups);
        mockContextService.Received(1).NotifyHotbarsChanged();
    }

    [Fact]
    public void DeleteGroup_RemovesGroupAndCleansAllAssignments() {
        var mockContextService = Substitute.For<IContextManagementService>();
        var mockConfigService = Substitute.For<IConfigurationService>();
        var context = new EmoteContext();

        context.EmoteGroups.Add(new EmoteGroup { Name = "Favorites" });
        context.EmoteToGroupMap[42] = "Favorites";
        context.SelectedGroups.Add("Favorites");

        mockContextService.GetCurrentContext().Returns(context);

        var service = new GroupManagementService(mockContextService, mockConfigService);
        service.DeleteGroup("Favorites");

        Assert.Empty(context.EmoteGroups);
        Assert.Empty(context.EmoteToGroupMap);
        Assert.Empty(context.SelectedGroups);
        mockConfigService.Received(1).Save();
    }
}