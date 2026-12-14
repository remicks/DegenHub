using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Platform;
using DegenHub.App.ViewModels;
using DegenHub.Core;
namespace DegenHub.App;

public interface ITrayHost : IDisposable
{
    bool IsAvailable { get; }
    NativeMenu Menu { get; }
    string? ToolTip { set; }
    event EventHandler? Clicked;
}
public sealed class AvaloniaTrayHost : ITrayHost
{
    private readonly Application app;
    private readonly TrayIcon icon;
    public NativeMenu Menu { get; } = new();
    public bool IsAvailable => icon.NativeMenuExporter is not null;
    public string? ToolTip { set => icon.ToolTipText = value; }
    public event EventHandler? Clicked;
    public AvaloniaTrayHost(Application app)
    {
        this.app = app;
        using var source = AssetLoader.Open(new Uri("avares://DegenHub.App/Assets/degenhub.ico"));
        icon = new TrayIcon { Icon = new WindowIcon(source), Menu = Menu, ToolTipText = "DegenHub", IsVisible = true };
        icon.Clicked += ForwardClick;
        try
        {
            var icons = TrayIcon.GetIcons(app);
            if (icons is null) TrayIcon.SetIcons(app, new TrayIcons { icon }); else icons.Add(icon);
        }
        catch { icon.Clicked -= ForwardClick; TrayIcon.GetIcons(app)?.Remove(icon); icon.Dispose(); throw; }
    }
    private void ForwardClick(object? sender, EventArgs args) => Clicked?.Invoke(this, args);
    public void Dispose()
    {
        icon.Clicked -= ForwardClick; TrayIcon.GetIcons(app)?.Remove(icon); icon.Dispose();
    }
}

/// <summary>Only saved preferences enable background behavior. The host is injected for isolated UI checks.</summary>
public sealed class TrayController : IDisposable
{
    private readonly MainViewModel model;
    private readonly MainWindow window;
    private readonly Func<ITrayHost> createHost;
    private ITrayHost? host;
    private bool disposed;
    public TrayController(MainViewModel model, MainWindow window, Func<ITrayHost> createHost)
    {
        this.model = model; this.window = window; this.createHost = createHost;
        model.PreferencesSaved += ApplySavedPreferences; model.PropertyChanged += ModelChanged;
        window.Closed += WindowClosed; window.PropertyChanged += WindowChanged; ApplySavedPreferences();
    }
    private void WindowClosed(object? sender, EventArgs e) => Dispose();
    private void WindowChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == Window.IsVisibleProperty || e.Property == Window.WindowStateProperty) RefreshMenu();
    }
    private void Clicked(object? sender, EventArgs e)
    {
        if (disposed || host?.IsAvailable != true) return;
        if (model.OperationBusy || window.OwnedWindows.Any(w => w.IsVisible))
        {
            window.Reveal();
            window.OwnedWindows.LastOrDefault(w => w.IsVisible)?.Activate();
            if (model.OperationBusy) model.Status = "Finish or cancel the current operation before hiding DegenHub.";
            return;
        }
        if (window.IsVisible && window.WindowState != WindowState.Minimized) window.Hide();
        else window.Reveal();
    }
    private void MenuNeedsUpdate(object? sender, EventArgs e) => RefreshMenu();
    private void ModelChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (host is null || e.PropertyName is not (nameof(model.OperationBusy) or nameof(model.UpdateCount) or nameof(model.OperationName) or nameof(model.SelfUpdateInstallAvailable) or nameof(model.InstalledCount))) return;
        var text = model.OperationBusy ? "DegenHub — " + model.OperationName
            : model.SelfUpdateInstallAvailable ? $"DegenHub — version {model.SelfUpdateLatest} is ready to install"
            : model.UpdateCount == "1" ? "DegenHub — 1 app update available" : $"DegenHub — {model.UpdateCount} app updates available";
        host.ToolTip = text[..Math.Min(120, text.Length)];
        // Windows does not ask for menu updates before showing it, so rebuild whenever its contents change.
        RefreshMenu();
    }
    private void ApplySavedPreferences()
    {
        if (disposed) return;
        if (!model.SavedTrayEnabled)
        {
            if (host is not null && !window.IsVisible) window.Reveal();
            RemoveHost(); model.TrayStatus = "Tray is off. Save preferences to enable it."; return;
        }
        try
        {
            if (host is null) { host = createHost(); host.Clicked += Clicked; host.Menu.NeedsUpdate += MenuNeedsUpdate; }
            window.IsTrayAvailable = host.IsAvailable;
            if (!host.IsAvailable) { if (!window.IsVisible) window.Reveal(); model.TrayStatus = "A tray icon is unavailable in this session. Closing the window will exit normally."; return; }
            model.TrayStatus = model.SavedCloseToTray ? "Tray enabled. Single-click the icon to show or hide the window. Closing the window keeps DegenHub running; use Quit or tray Exit to stop it." : "Tray enabled. Single-click the icon to show or hide the window. Closing the window still exits DegenHub.";
            RefreshMenu(); ModelChanged(this, new(nameof(model.UpdateCount)));
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or InvalidDataException or System.ComponentModel.Win32Exception or NotSupportedException)
        {
            if (!window.IsVisible) window.Reveal(); RemoveHost(); model.TrayStatus = "Tray could not be created. Closing the window will exit normally.";
        }
    }
    public void RefreshMenu()
    {
        if (host is null) return;
        var menu = host.Menu; menu.Items.Clear();
        NativeMenuItem Item(string text, EventHandler action, bool enabled = true)
        { var item = new NativeMenuItem(text) { IsEnabled = enabled }; item.Click += action; menu.Items.Add(item); return item; }
        var visible = window.IsVisible && window.WindowState != WindowState.Minimized;
        Item(visible ? "Hide DegenHub" : "Open DegenHub", Clicked, !visible || !model.OperationBusy);
        Item("Settings", (_, _) =>
        {
            window.Reveal();
            if (window.OwnedWindows.LastOrDefault(w => w.IsVisible) is { } dialog) dialog.Activate();
            else model.Page = "Settings";
        });
        Item(model.OperationBusy ? "Active: " + model.OperationName : $"Available app updates: {model.UpdateCount}", (_, _) => { window.Reveal(); model.Page = "Updates"; }, false);
        if (model.SelfUpdateInstallAvailable)
            Item("Install DegenHub " + model.SelfUpdateLatest, (_, _) => UiErrors.Fire(async () => { window.Reveal(); await model.SelfUpdateInstallCommand.ExecuteAsync(null); }), !model.OperationBusy);
        menu.Items.Add(new NativeMenuItemSeparator());
        foreach (var app in model.Applications.Where(a => a.Installations.Count == 1 && a.Installations[0].ExecutablePresent))
            Item("Launch " + app.Name, (_, _) => UiErrors.Fire(async () => { window.Reveal(); await model.ManageAsync(app, AppAction.Launch); }), !model.OperationBusy);
        menu.Items.Add(new NativeMenuItemSeparator());
        Item("Check for updates", (_, _) => UiErrors.Fire(async () => {
            if (!model.CheckCommand.IsRunning) await model.CheckCommand.ExecuteAsync(null);
            if (!model.SelfUpdateCheckCommand.IsRunning) await model.SelfUpdateCheckCommand.ExecuteAsync(null);
        }), !model.OperationBusy);
        Item("Exit", (_, _) => window.RequestExit(), !model.OperationBusy);
    }
    private void RemoveHost()
    {
        window.IsTrayAvailable = false;
        if (host is null) return;
        host.Clicked -= Clicked; host.Menu.NeedsUpdate -= MenuNeedsUpdate; host.Dispose(); host = null;
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        model.PreferencesSaved -= ApplySavedPreferences; model.PropertyChanged -= ModelChanged; window.Closed -= WindowClosed;
        window.PropertyChanged -= WindowChanged; RemoveHost();
    }
}
