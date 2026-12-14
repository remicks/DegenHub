using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using DegenHub.Core;
using DegenHub.Infrastructure;
using Avalonia.Platform.Storage;
using System.Text;
namespace DegenHub.App;

public sealed partial class MainWindow
{
    private readonly IWorkspaceStore? workspaceStore;
    private readonly TaskCompletionSource startupReady = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private WindowPlacement? normalPlacement;
    private bool workspaceReady, restoringWorkspace, workspaceSaving, workspaceSaved, workspaceLoadFailed;
    public async Task RouteActivationAsync(IReadOnlyList<string> ids)
    {
        Reveal();
        await startupReady.Task.WaitAsync(lifetime.Token);
        if (ids.Count == 0) return;
        await ShowSetupAppsAsync(ids);
    }
    private IReadOnlyList<DisplayWorkArea> DisplayAreas() => Screens.All.OrderByDescending(s => s.IsPrimary)
        .Select(s => new DisplayWorkArea(s.WorkingArea.X, s.WorkingArea.Y, s.WorkingArea.Width, s.WorkingArea.Height, s.Scaling)).ToArray();
    private void TrackNormalPlacement()
    {
        if (!workspaceReady || restoringWorkspace || WindowState != WindowState.Normal || Bounds.Width < 100 || Bounds.Height < 100) return;
        normalPlacement = new(Position.X, Position.Y, Bounds.Width, Bounds.Height, Screens.ScreenFromWindow(this)?.Scaling ?? 1);
    }
    private async Task RestoreWorkspaceAsync()
    {
        if (workspaceStore is null) return;
        try
        {
            if (!model.SavedRememberWorkspace) { model.WorkspaceStatus = "Remembering window and view choices is off."; return; }
            var state = await workspaceStore.LoadAsync(lifetime.Token);
            if (state is null) return;
            state.Validate(); restoringWorkspace = true;
            var areas = DisplayAreas();
            if (state.Window is { } placement && areas.Count > 0)
            {
                var fit = WorkspaceState.Fit(placement, areas); normalPlacement = fit with { Maximized = false };
                WindowStartupLocation = WindowStartupLocation.Manual;
                MinWidth = Math.Min(800, fit.Width); MinHeight = Math.Min(560, fit.Height);
                Width = fit.Width; Height = fit.Height; Position = new(fit.X, fit.Y);
                if (fit.Maximized) WindowState = WindowState.Maximized;
            }
            model.Filter = state.Filter; model.Sort = state.Sort; model.Page = state.Page;
            model.WorkspaceStatus = "Restored window and view choices. Search text was not restored.";
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        { workspaceLoadFailed = true; model.WorkspaceStatus = "Saved window/view data could not be read. Defaults are in use; the original file was retained. Turn remembering off and Save to clear it."; }
        finally { restoringWorkspace = false; workspaceReady = true; TrackNormalPlacement(); }
    }
    private void WorkspacePreferencesSaved() => UiErrors.Fire(WorkspacePreferencesSavedAsync);
    private async Task WorkspacePreferencesSavedAsync()
    {
        if (workspaceStore is null) return;
        try
        {
            if (model.SavedRememberWorkspace) { model.WorkspaceStatus = "Window and view choices will be remembered on normal exit. Search text is never stored."; return; }
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token); timeout.CancelAfter(TimeSpan.FromSeconds(2));
            await workspaceStore.ClearAsync(timeout.Token);
            workspaceLoadFailed = false;
            model.WorkspaceStatus = "Remembering is off. Previously saved window/view data was cleared.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or OperationCanceledException)
        { model.WorkspaceStatus = "Remembering is off. Previously saved window/view data could not be cleared and will not be restored."; }
    }
    private async Task PersistWorkspaceAndCloseAsync()
    {
        if (workspaceSaving || workspaceStore is null) return;
        workspaceSaving = true; IsEnabled = false;
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            if (model.SavedRememberWorkspace && workspaceReady && !workspaceLoadFailed)
            {
                TrackNormalPlacement();
                var state = new WorkspaceState { Window = normalPlacement is null ? null : normalPlacement with { Maximized = WindowState == WindowState.Maximized || WindowState == WindowState.Minimized && lastUnminimizedMaximized },
                    Page = model.Page, Filter = model.Filter, Sort = model.Sort };
                await workspaceStore.SaveAsync(state, timeout.Token);
            }
            else if (!model.SavedRememberWorkspace) await workspaceStore.ClearAsync(timeout.Token);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or OperationCanceledException)
        { model.WorkspaceStatus = "Window/view choices could not be saved. Existing data was retained."; }
        finally
        {
            workspaceSaved = true; IsEnabled = true;
            Dispatcher.UIThread.Post(Close);
        }
    }
    private Control WorkspaceBackupActions()
    {
        var export = new Button { Content = "Preview workspace backup", Name = "WorkspaceBackup" };
        export.Click += (_, _) => UiErrors.Fire(async () =>
        {
            var backup = new WorkspaceState { Page = model.LastWorkspacePage, Filter = model.Filter, Sort = model.Sort };
            await ShowExportPreviewAsync("Workspace backup", Encoding.UTF8.GetString(WorkspaceBackupFormat.Export(backup)),
                "DegenHub.workspace.json", "Only the last non-Settings page, catalog filter and sort are included. No paths, searches, permissions, or settings.");
        });
        var import = new Button { Content = "Preview workspace restore", Name = "WorkspaceRestore" };
        import.Click += (_, _) => UiErrors.Fire(async () =>
        {
            import.IsEnabled = false;
            try
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Choose a workspace backup", AllowMultiple = false,
                    FileTypeFilter = [new FilePickerFileType("Workspace backup") { Patterns = ["*.workspace.json"] }]
                });
                if (files.Count != 1) return;
                await using var input = await files[0].OpenReadAsync();
                var data = new byte[WorkspaceBackupFormat.MaximumBytes + 1]; int used = 0, read;
                while (used < data.Length && (read = await input.ReadAsync(data.AsMemory(used), lifetime.Token)) > 0) used += read;
                await PreviewWorkspaceRestoreAsync(WorkspaceBackupFormat.Import(data.AsMemory(0, used)));
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or NotSupportedException or InvalidOperationException)
            { model.Status = "Workspace backup could not be read. Choose a valid DegenHub workspace file. No changes were applied."; }
            finally { import.IsEnabled = true; }
        });
        var actions = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
        actions.Children.Add(export); actions.Children.Add(import); return actions;
    }

    public async Task PreviewWorkspaceRestoreAsync(WorkspaceState state)
    {
        state.Validate();
        if (!await ConfirmSelfUpdateOnUiAsync("Restore workspace view?",
            $"Page: {state.Page}\nFilter: {state.Filter}\nSort: {state.Sort}\n\nOnly these view choices change. Other drafts and settings stay as they are. The choices are remembered on normal exit only if that option is already enabled.",
            "Apply view", "Workspace restore - DegenHub")) return;
        model.Filter = state.Filter; model.Sort = state.Sort; model.Page = state.Page;
        model.Status = "Workspace view applied. No preferences were changed.";
    }

    private bool lastUnminimizedMaximized;
}
