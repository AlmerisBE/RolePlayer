namespace RolePlayer.UI.Statistics.Commands;

using Dalamud.Plugin.Services;
using RolePlayer.Core.Statistics.Contracts;
using RolePlayer.UI.Command.Contracts;
using RolePlayer.UI.Localization.Contracts;
using System;
using System.Linq;

public class StatisticsCommand : ICommand {
    private IEmoteStatisticsService statisticsService;
    private IChatGui chatGui;
    private ILocalizationService localization;

    public string CommandTrigger => "stats";
    public string Description => "Prints a summary of your emote and Penumbra mod statistics. Usage: /rp stats [reset]";

    public StatisticsCommand(
        IEmoteStatisticsService statisticsService,
        IChatGui chatGui,
        ILocalizationService localization) {

        this.statisticsService = statisticsService;
        this.chatGui = chatGui;
        this.localization = localization;
    }

    public void Execute(string arguments) {
        string arg = arguments.Trim();

        if (arg.Equals("reset", StringComparison.OrdinalIgnoreCase)) {
            this.statisticsService.ResetCharacterStatistics();
            this.chatGui.Print($"[RolePlayer] {this.localization.Translate("stats_cmd_reset_done")}");
            return;
        }

        int total = this.statisticsService.TotalEmoteExecutions;
        if (total == 0) {
            this.chatGui.Print($"[RolePlayer] {this.localization.Translate("stats_empty_emotes")}");
            return;
        }

        var topEmotes = this.statisticsService.GetTopEmotes(3);
        var topMods = this.statisticsService.GetTopMods(3);

        string emotesSummary = string.Join(", ", topEmotes.Select(e => $"{e.Name} ({e.PlayCount})"));
        this.chatGui.Print($"[RolePlayer] {this.localization.Translate("stats_cmd_summary", total, this.statisticsService.SessionEmoteExecutions, emotesSummary)}");

        if (topMods.Count > 0) {
            string modsSummary = string.Join(", ", topMods.Select(m => $"{m.ModName} ({m.PlayCount})"));
            this.chatGui.Print($"[RolePlayer] {this.localization.Translate("stats_cmd_top_mods", modsSummary)}");
        }
    }
}