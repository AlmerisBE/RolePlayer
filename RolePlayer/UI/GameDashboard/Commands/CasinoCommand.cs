namespace RolePlayer.UI.GameDashboard.Commands;

using RolePlayer.Core.GameEngine.Contracts;
using RolePlayer.Core.GameEngine.Models;
using RolePlayer.UI.Command.Contracts;
using RolePlayer.UI.GameDashboard.Contracts;
using System;

public class CasinoCommand : ICommand {
    private readonly ICasinoDashboardWindow casinoWindow;
    private readonly ICasinoSessionService casinoSession;
    private readonly ICasinoDashboardPresenter presenter;

    public string CommandTrigger => "casino";
    public string Description => "Opens the Casino dashboard, or broadcasts open tables with '/rp casino shout [intro]'.";

    public CasinoCommand(
        ICasinoDashboardWindow casinoWindow,
        ICasinoSessionService casinoSession,
        ICasinoDashboardPresenter presenter) {
        this.casinoWindow = casinoWindow;
        this.casinoSession = casinoSession;
        this.presenter = presenter;
    }

    public void Execute(string arguments) {
        string trimmed = arguments?.Trim() ?? string.Empty;
        if (trimmed.StartsWith("shout", StringComparison.OrdinalIgnoreCase)) {
            string customIntro = trimmed.Length > 5 ? trimmed.Substring(5).Trim() : string.Empty;
            string introToUse = !string.IsNullOrWhiteSpace(customIntro) ? customIntro : this.presenter.AdvertisementIntro;
            this.casinoSession.BroadcastAdvertisement(introToUse, GameChatChannel.Shout);
            return;
        }

        this.casinoWindow.OpenCasinoWindow();
    }
}
