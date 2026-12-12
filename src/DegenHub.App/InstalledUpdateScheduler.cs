using Avalonia.Threading;
using DegenHub.App.ViewModels;
namespace DegenHub.App;

public interface IAppCheckTimer : IDisposable
{
    event EventHandler? Tick;
    void Start(TimeSpan interval);
    void Stop();
}
public sealed class DispatcherAppCheckTimer : IAppCheckTimer
{
    private readonly DispatcherTimer timer = new();
    public event EventHandler? Tick;
    public DispatcherAppCheckTimer() => timer.Tick += ForwardTick;
    private void ForwardTick(object? sender, EventArgs args) => Tick?.Invoke(this, args);
    public void Start(TimeSpan interval) { timer.Interval = interval; timer.Start(); }
    public void Stop() => timer.Stop();
    public void Dispose() { timer.Stop(); timer.Tick -= ForwardTick; }
}
/// <summary>A single interval timer runs only for saved opt-in; no polling while disabled.</summary>
public sealed class InstalledUpdateScheduler : IDisposable
{
    private readonly MainViewModel model;
    private readonly IAppCheckTimer timer;
    private int runningHours;
    private bool disposed;
    public InstalledUpdateScheduler(MainViewModel model, IAppCheckTimer timer)
    {
        this.model = model; this.timer = timer;
        timer.Tick += Tick; model.PreferencesSaved += ApplySaved; ApplySaved();
    }
    private void ApplySaved()
    {
        if (disposed) return;
        int hours = model.SavedAutomaticAppUpdateChecks ? model.SavedAppCheckIntervalHours : 0;
        if (hours == runningHours) return;
        timer.Stop(); model.AutomaticAppCheckCommand.Cancel(); runningHours = hours;
        if (hours > 0) timer.Start(TimeSpan.FromHours(hours));
        else model.AutomaticAppCheckStatus = "Installed-app automatic checks are off.";
    }
    private async void Tick(object? sender, EventArgs e)
    {
        if (disposed || !model.SavedAutomaticAppUpdateChecks || !model.SavedAppChannelsSelected || model.OperationBusy || model.CheckCommand.IsRunning || model.AutomaticAppCheckCommand.IsRunning) return;
        try { await model.AutomaticAppCheckCommand.ExecuteAsync(null); }
        catch (OperationCanceledException) { }
        catch (Exception ex) when (ex is IOException or InvalidDataException or HttpRequestException or InvalidOperationException or ArgumentException or System.Text.Json.JsonException or System.Security.SecurityException)
        { model.AutomaticAppCheckStatus = "Scheduled check could not complete. The next attempt uses the saved interval."; }
        // A timer callback is async void: anything else that escaped here would end the process.
        catch (Exception ex) when (!UiErrors.IsFatal(ex))
        { UiErrors.Log(ex, "scheduled check"); model.AutomaticAppCheckStatus = "Scheduled check could not complete. The next attempt uses the saved interval."; }
    }
    public void Dispose()
    {
        if (disposed) return; disposed = true;
        timer.Tick -= Tick; model.PreferencesSaved -= ApplySaved; timer.Dispose(); model.AutomaticAppCheckCommand.Cancel();
    }
}
