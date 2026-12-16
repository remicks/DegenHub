using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using DegenHub.Infrastructure;
namespace DegenHub.App;

public sealed partial class MainWindow
{
    private Task ShowDiagnosticReportAsync() => ShowExportPreviewAsync("Diagnostic report", model.BuildDiagnosticReport(), "DegenHub-diagnostics.json",
        "Only the shown fields are included. Review before copying or saving. Nothing is uploaded automatically.");

    private Control PaletteSharingControls()
    {
        var export = new Button { Name = "ExportFamilyPalette", Content = "Export family palette" };
        export.Click += (_, _) => UiErrors.Fire(async () =>
        {
            if (model.UseCustomAccent && !model.AccentIsValid) { model.SaveStatus = "Fix the accent before exporting a palette."; return; }
            var accent = model.UseCustomAccent ? model.Accent : DegenHub.Core.AppearanceCatalog.Theme(model.Theme).Accent;
            var json = Encoding.UTF8.GetString(FamilyPaletteFormat.Export(accent));
            await ShowExportPreviewAsync("Family palette", json, "DegenHub.palette.json", "Only the accent is included. Other apps keep their appearance settings and branding.");
        });
        var import = new Button { Name = "ImportFamilyPalette", Content = "Import family palette" };
        import.Click += (_, _) => UiErrors.Fire(async () =>
        {
            import.IsEnabled = false;
            try
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Choose a family palette", AllowMultiple = false,
                    FileTypeFilter = [new FilePickerFileType("Family palette") { Patterns = ["*.palette.json"] }]
                });
                if (files.Count != 1) return;
                await using var input = await files[0].OpenReadAsync();
                using var buffer = new MemoryStream();
                byte[] chunk = new byte[FamilyPaletteFormat.MaximumBytes + 1];
                while (buffer.Length <= FamilyPaletteFormat.MaximumBytes)
                {
                    int count = await input.ReadAsync(chunk.AsMemory(0, chunk.Length - (int)buffer.Length), lifetime.Token);
                    if (count == 0) break;
                    buffer.Write(chunk, 0, count);
                }
                var accent = FamilyPaletteFormat.Import(buffer.ToArray());
                if (!await ConfirmSelfUpdateOnUiAsync("Preview family accent", accent + " will override only the accent. Save appearance to keep it, or Discard preview to undo it.", "Preview accent", "Family palette — DegenHub")) return;
                model.UseCustomAccent = true; model.Accent = accent;
                model.SaveStatus = "Family accent previewed. Save appearance to keep it.";
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException or ArgumentException or InvalidOperationException or NotSupportedException)
            { model.SaveStatus = "Could not import the palette. Choose a version 1 .palette.json with a valid accent and no extra fields."; }
            finally { import.IsEnabled = true; }
        });
        var actions = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 }; actions.Children.Add(import); actions.Children.Add(export);
        return Panel(Stack(Text("Family palette", "heading"), Text("Share just the accent (.palette.json) across family apps. Themes, backgrounds, apps and settings stay unchanged.", "muted"), actions));
    }

    private async Task ShowExportPreviewAsync(string title, string text, string suggestedName, string explanation)
    {
        var dialog = new Window { Title = title + " — DegenHub", Width = 720, Height = 640, MinWidth = 480, MinHeight = 400,
            WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var preview = new TextBox { Text = text, IsReadOnly = true, AcceptsReturn = true, TextWrapping = Avalonia.Media.TextWrapping.Wrap,
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch, Name = "ExportPreview" };
        Avalonia.Automation.AutomationProperties.SetName(preview, title + " content");
        var feedback = Text(explanation, "muted");
        var copy = new Button { Content = "Copy JSON" };
        copy.Click += (_, _) => UiErrors.Fire(async () =>
        {
            try
            {
                if (dialog.Clipboard is not { } clipboard) { feedback.Text = "Clipboard is unavailable. Save a file instead."; return; }
                await clipboard.SetTextAsync(text); feedback.Text = "Copied. Review the report before sharing it.";
            }
            catch (Exception ex) when (ex is InvalidOperationException or NotSupportedException or IOException or System.Runtime.InteropServices.ExternalException)
            { feedback.Text = "Could not copy the report. Save a file instead."; }
        });
        var save = new Button { Content = "Save JSON file", Classes = { "primary" } };
        save.Click += (_, _) => UiErrors.Fire(async () =>
        {
            save.IsEnabled = false;
            try
            {
                var file = await dialog.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = "Save " + title,
                    SuggestedFileName = suggestedName, DefaultExtension = "json", ShowOverwritePrompt = true,
                    FileTypeChoices = [new FilePickerFileType("JSON document") { Patterns = [suggestedName.EndsWith(".palette.json", StringComparison.Ordinal) ? "*.palette.json" : suggestedName.EndsWith(".workspace.json", StringComparison.Ordinal) ? "*.workspace.json" : "*.json"] }] });
                if (file is null) return;
                await using var output = await file.OpenWriteAsync();
                if (output.CanSeek) output.SetLength(0);
                await output.WriteAsync(Encoding.UTF8.GetBytes(text)); await output.FlushAsync();
                feedback.Text = "Saved. Nothing was uploaded.";
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or NotSupportedException)
            { feedback.Text = "The file could not be saved. Choose another writable location."; }
            finally { save.IsEnabled = true; }
        });
        var close = new Button { Content = "Close", IsCancel = true, IsDefault = true }; close.Click += (_, _) => dialog.Close();
        var buttons = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 }; buttons.Children.Add(copy); buttons.Children.Add(save); buttons.Children.Add(close);
        var footer = Stack(feedback, buttons); Grid.SetRow(footer, 2);
        var layout = new Grid { RowDefinitions = new("Auto,*,Auto"), RowSpacing = 12, Margin = new(24) };
        layout.Children.Add(Text(title, "heading")); Grid.SetRow(preview, 1); layout.Children.Add(preview); layout.Children.Add(footer);
        dialog.Content = layout; await dialog.ShowDialog(this);
    }

    private Control ProfileSharingControls()
    {
        var export = new Button { Content = "Export appearance profile", Name = "ExportAppearanceProfile" };
        export.Click += (_, _) => UiErrors.Fire(async () =>
        {
            try
            {
                var bytes = AppearanceProfileFormat.Export(model.ExportAppearanceProfile());
                await ShowExportPreviewAsync("Appearance profile", Encoding.UTF8.GetString(bytes), "DegenHub-appearance.json",
                    "Includes this appearance preview only. App channels, notifications, scheduling, trust and installation data are excluded.");
            }
            catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
            { model.SaveStatus = "Fix invalid appearance values before exporting."; }
        });
        var import = new Button { Content = "Import appearance profile", Name = "ImportAppearanceProfile" };
        import.Click += (_, _) => UiErrors.Fire(async () =>
        {
            import.IsEnabled = false;
            try
            {
                var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = "Choose an appearance profile", AllowMultiple = false,
                    FileTypeFilter = [new FilePickerFileType("JSON appearance profile") { Patterns = ["*.json"] }] });
                if (files.Count != 1) return;
                await using var input = await files[0].OpenReadAsync(); using var buffer = new MemoryStream();
                var block = new byte[4096]; int count;
                while ((count = await input.ReadAsync(block)) != 0)
                {
                    if (buffer.Length + count > AppearanceProfileFormat.MaximumBytes) throw new InvalidDataException("Profile is too large.");
                    buffer.Write(block, 0, count);
                }
                var profile = AppearanceProfileFormat.Import(buffer.ToArray());
                var dialog = new Window { Title = "Review appearance profile — DegenHub", Width = 560, Height = 440, MinWidth = 440, MinHeight = 320,
                    WindowStartupLocation = WindowStartupLocation.CenterOwner };
                var cancel = new Button { Content = "Cancel", IsDefault = true, IsCancel = true }; cancel.Click += (_, _) => dialog.Close(false);
                var apply = new Button { Content = "Preview this appearance", Classes = { "primary" } }; apply.Click += (_, _) => dialog.Close(true);
                var buttons = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 }; buttons.Children.Add(cancel); buttons.Children.Add(apply);
                var details = Stack(Text("Review appearance", "heading"), Text($"Palette: {profile.Theme}\nMode: {profile.ThemeMode}\nAccent: {profile.Accent} (custom: {profile.UseCustomAccent})\nFonts: {profile.BodyFont} / {profile.HeadingFont}\nText size: {profile.TextSize}\nSpacing: {profile.Density}\nRounded corners: {profile.RoundedCorners}\nNavigation: {profile.SidebarSide}, width {profile.NavigationWidth}\nCompact navigation: {profile.CompactNavigation}", "muted"),
                    Text("This replaces the current appearance preview. Other settings are preserved. Save appearance keeps it; Discard preview restores your saved choices.", "muted"));
                var layout = new Grid { RowDefinitions = new("*,Auto"), RowSpacing = 12, Margin = new(24) };
                layout.Children.Add(new ScrollViewer { Content = details }); Grid.SetRow(buttons, 1); layout.Children.Add(buttons); dialog.Content = layout;
                if (await dialog.ShowDialog<bool>(this)) model.PreviewAppearanceProfile(profile);
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException or InvalidOperationException or NotSupportedException)
            { model.SaveStatus = "The profile could not be imported. Use a supported JSON appearance profile up to 16 KB with bundled fonts and valid colors."; }
            finally { import.IsEnabled = true; }
        });
        var actions = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 }; actions.Children.Add(export); actions.Children.Add(import);
        return Panel(Stack(Text("Share your appearance", "heading"), Text("Export a small profile or preview one from another PC. Profiles contain validated appearance choices and never install fonts or fetch external assets.", "muted"), actions));
    }
}
