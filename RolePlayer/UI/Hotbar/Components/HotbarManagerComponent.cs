namespace RolePlayer.UI.Hotbar.Components;

using Dalamud.Interface.Windowing;
using Dalamud.Plugin;
using RolePlayer.Core.Configuration.Contracts;
using RolePlayer.Core.Emotes.Contracts;
using RolePlayer.UI.Hotbar.Contracts;
using RolePlayer.UI.Hotbar.Windows;
using RolePlayer.UI.Themes.Contracts;
using System;
using System.Collections.Generic;

public class HotbarManagerComponent : IDisposable {
    private IDalamudPluginInterface pluginInterface;
    private IContextManagementService contextService;
    private IEmoteCache emoteCache;
    private IHotbarWindowFactory windowFactory;
    private IThemeManagementService themeService;

    private WindowSystem windowSystem;
    private Dictionary<Guid, HotbarWindow> activeWindows = new();
    private List<Guid> staleWindowIdsBuffer = new();
    private bool needsRefresh = false;

    public HotbarManagerComponent(
        IDalamudPluginInterface pluginInterface,
        IContextManagementService contextService,
        IEmoteCache emoteCache,
        IHotbarWindowFactory windowFactory,
        IThemeManagementService themeService) {

        this.pluginInterface = pluginInterface;
        this.contextService = contextService;
        this.emoteCache = emoteCache;
        this.windowFactory = windowFactory;
        this.themeService = themeService;

        this.windowSystem = new WindowSystem("RolePlayer_Hotbars");

        this.pluginInterface.UiBuilder.Draw += this.OnDraw;

        this.emoteCache.CacheUpdated += this.RequestRefresh;
        this.contextService.ContextChanged += this.RequestRefresh;
        this.contextService.HotbarsChanged += this.RequestRefresh;

        this.RequestRefresh();
    }

    public void RequestRefresh() {
        this.needsRefresh = true;
    }

    private void OnDraw() {
        if (this.needsRefresh) {
            this.PerformRefreshWindows();
            this.needsRefresh = false;
        }

        foreach (var window in this.activeWindows.Values) window.Update();

        this.themeService.PushTheme();
        try {
            this.windowSystem.Draw();
        }
        finally {
            this.themeService.PopTheme();
        }
    }

    private void PerformRefreshWindows() {
        var context = this.contextService.GetCurrentContext();
        var validIds = new HashSet<Guid>();

        foreach (var hotbarConfig in context.Hotbars) {
            validIds.Add(hotbarConfig.Id);

            if (this.activeWindows.TryGetValue(hotbarConfig.Id, out var existingWindow))
                existingWindow.UpdateConfig(hotbarConfig);
            else {
                var window = this.windowFactory.Create(hotbarConfig);
                this.windowSystem.AddWindow(window);
                this.activeWindows[hotbarConfig.Id] = window;
            }
        }

        this.staleWindowIdsBuffer.Clear();
        foreach (var id in this.activeWindows.Keys)
            if (!validIds.Contains(id)) this.staleWindowIdsBuffer.Add(id);

        foreach (var id in this.staleWindowIdsBuffer) {
            var windowToRemove = this.activeWindows[id];
            this.windowSystem.RemoveWindow(windowToRemove);
            windowToRemove.Dispose();
            this.activeWindows.Remove(id);
        }

        this.staleWindowIdsBuffer.Clear();
    }

    public void Dispose() {
        this.pluginInterface.UiBuilder.Draw -= this.OnDraw;
        this.emoteCache.CacheUpdated -= this.RequestRefresh;
        this.contextService.ContextChanged -= this.RequestRefresh;
        this.contextService.HotbarsChanged -= this.RequestRefresh;

        foreach (var window in this.activeWindows.Values) {
            this.windowSystem.RemoveWindow(window);
            window.Dispose();
        }

        this.activeWindows.Clear();
    }
}