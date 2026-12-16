namespace RolePlayer.Tests.Core.Macros.Services;

using NSubstitute;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Configuration.Models;
using RolePlayer.Core.Macros.Models;
using RolePlayer.Core.Macros.Services;
using System;
using System.Collections.Generic;
using Xunit;

public class MacroManagementServiceTests {
    [Fact]
    public void AppendToMacro_AddsCommandWithNewline_WhenContentIsNotEmpty() {
        var mockConfigService = Substitute.For<IConfigurationService>();
        var mockContextService = Substitute.For<IContextManagementService>();
        var profile = new CharacterProfile();
        var macro = new RoleplayMacro { Content = "/bow", CommandId = 1 };

        profile.Macros.Add(macro);
        mockConfigService.GetCurrentProfile().Returns(profile);

        using var service = new MacroManagementService(mockConfigService, mockContextService);
        service.AppendToMacro(macro.Id, "/sit");

        Assert.Equal("/bow\n/sit", macro.Content);
        mockConfigService.Received(1).Save();
    }

    [Fact]
    public void AppendToMacro_DoesNotAddNewline_WhenContentIsEmpty() {
        var mockConfigService = Substitute.For<IConfigurationService>();
        var mockContextService = Substitute.For<IContextManagementService>();
        var profile = new CharacterProfile();
        var macro = new RoleplayMacro { Content = string.Empty, CommandId = 1 };

        profile.Macros.Add(macro);
        mockConfigService.GetCurrentProfile().Returns(profile);

        using var service = new MacroManagementService(mockConfigService, mockContextService);
        service.AppendToMacro(macro.Id, "/sit");

        Assert.Equal("/sit", macro.Content);
        mockConfigService.Received(1).Save();
    }

    [Fact]
    public void AppendToMacro_DoesNothing_WhenMacroIsLocked() {
        var mockConfigService = Substitute.For<IConfigurationService>();
        var mockContextService = Substitute.For<IContextManagementService>();
        var profile = new CharacterProfile();
        var macro = new RoleplayMacro { Content = "/bow", IsLocked = true, CommandId = 1 };

        profile.Macros.Add(macro);
        mockConfigService.GetCurrentProfile().Returns(profile);

        using var service = new MacroManagementService(mockConfigService, mockContextService);
        service.AppendToMacro(macro.Id, "/sit");

        Assert.Equal("/bow", macro.Content);
        mockConfigService.DidNotReceive().Save();
    }

    [Fact]
    public void DeleteMacro_CascadesCleanupAcrossHotkeysTagsGroupsAndHotbars() {
        var mockConfigService = Substitute.For<IConfigurationService>();
        var mockContextService = Substitute.For<IContextManagementService>();

        var macro = new RoleplayMacro { Id = Guid.NewGuid(), CommandId = 1, Name = "RP Intro" };
        var profile = new CharacterProfile();
        profile.Macros.Add(macro);
        profile.Hotkeys.Add(new HotkeyBinding {
            Action = new ActionReference { Type = ActionType.Macro, MacroId = macro.Id }
        });

        var context = new EmoteContext();
        context.MacroTags[macro.Id] = new HashSet<string> { "Greeting" };
        context.MacroToGroupMap[macro.Id] = "Social";
        var hotbar = new HotbarConfig();
        hotbar.ManualMacroIds.Add(macro.Id);
        hotbar.CustomOrder.Add($"M:{macro.Id}");
        context.Hotbars.Add(hotbar);

        var config = new PluginConfiguration();
        config.Contexts[context.Id] = context;

        mockConfigService.GetConfig().Returns(config);
        mockConfigService.GetCurrentProfile().Returns(profile);

        using var service = new MacroManagementService(mockConfigService, mockContextService);
        service.DeleteMacro(macro.Id);

        Assert.Empty(profile.Macros);
        Assert.Empty(profile.Hotkeys);
        Assert.False(context.MacroTags.ContainsKey(macro.Id));
        Assert.False(context.MacroToGroupMap.ContainsKey(macro.Id));
        Assert.Empty(hotbar.ManualMacroIds);
        Assert.Empty(hotbar.CustomOrder);
        mockContextService.Received(1).NotifyHotbarsChanged();
    }
}