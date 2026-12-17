namespace RolePlayer.Tests.UI.Statistics.Commands;

using Dalamud.Plugin.Services;
using NSubstitute;
using RolePlayer.Core.Statistics.Contracts;
using RolePlayer.Core.Statistics.Models;
using RolePlayer.UI.Localization.Contracts;
using RolePlayer.UI.Statistics.Commands;
using System.Collections.Generic;
using Xunit;

public class StatisticsCommandTests {
    [Fact]
    public void Execute_PrintsSummaryOrResetsWhenRequested() {
        var statsService = Substitute.For<IEmoteStatisticsService>();
        var chatGui = Substitute.For<IChatGui>();
        var localization = Substitute.For<ILocalizationService>();
        localization.Translate(Arg.Any<string>(), Arg.Any<object[]>()).Returns(ci => ci.Arg<string>());
        localization.Translate(Arg.Any<string>()).Returns(ci => ci.Arg<string>());

        statsService.TotalEmoteExecutions.Returns(12);
        statsService.SessionEmoteExecutions.Returns(4);
        statsService.GetTopEmotes(3).Returns(new List<EmoteUsageSummary> {
            new EmoteUsageSummary { EmoteId = 55, Name = "Dance", PlayCount = 7 }
        });
        statsService.GetTopMods(3).Returns(new List<ModUsageSummary> {
            new ModUsageSummary { ModName = "Tavern Pack", PlayCount = 5 }
        });

        var command = new StatisticsCommand(statsService, chatGui, localization);

        command.Execute(string.Empty);
        chatGui.Received(2).Print(Arg.Any<string>());

        command.Execute("reset");
        statsService.Received(1).ResetCharacterStatistics();
    }
}