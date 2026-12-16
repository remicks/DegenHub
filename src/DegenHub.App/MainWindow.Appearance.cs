using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Styling;
using DegenHub.Core;
namespace DegenHub.App;

public sealed partial class MainWindow
{
    private bool applyingAppearance;
    private bool appearanceWindowClosed;
    private readonly Image themeBackdrop = new() { Name = "FamilyThemeBackground", Stretch = Stretch.UniformToFill, Opacity = AppearanceCatalog.BackdropOpacity, ZIndex = -1, IsHitTestVisible = false, IsVisible = false, ClipToBounds = true };
    private Bitmap? backdropBitmap;
    private string? backdropAsset;
    private void SystemColorValuesChanged(object? sender, PlatformColorValues colors)
    {
        if (Avalonia.Threading.Dispatcher.UIThread.CheckAccess()) ApplyAppearance();
        else Avalonia.Threading.Dispatcher.UIThread.Post(ApplyAppearance);
    }
    private void ApplyThemeBackground(string theme)
    {
        var asset = AppearanceCatalog.BackgroundFor(theme, Application.Current?.PlatformSettings?.GetColorValues().ContrastPreference == ColorContrastPreference.High);
        if (asset == backdropAsset) return;
        ReleaseThemeBackground();
        if (asset is null) return;
        try
        {
            // Only catalog-owned names reach this local resource URI; profiles cannot supply filenames or URLs.
            using var input = AssetLoader.Open(new Uri("avares://DegenHub.App/Assets/ThemeBackgrounds/" + asset));
            backdropBitmap = Bitmap.DecodeToWidth(input, 1600);
            themeBackdrop.Source = backdropBitmap;
            themeBackdrop.IsVisible = true;
            backdropAsset = asset;
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or InvalidOperationException or NotSupportedException) { }
    }
    private void ReleaseThemeBackground()
    {
        themeBackdrop.Source = null;
        themeBackdrop.IsVisible = false;
        backdropBitmap?.Dispose();
        backdropBitmap = null;
        backdropAsset = null;
    }
    private string lastValidAccent = "#EAC75F";
    private void ApplicationThemeChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    { if (e.Property.Name == "ActualThemeVariant" && model.ThemeMode == "System") ApplyAppearance(); }
    public static FontFamily ResolveFont(string name) => FamilyTheme.ResolveFont(name);
    private void ApplyAppearance()
    {
        var app = Application.Current;
        if (app is null || applyingAppearance || appearanceWindowClosed) return;
        applyingAppearance = true;
        try
        {
            app.RequestedThemeVariant = model.ThemeMode switch { "System" => ThemeVariant.Default, "Light" => ThemeVariant.Light, _ => ThemeVariant.Dark };
            bool light = app.ActualThemeVariant == ThemeVariant.Light;
            if (AppearanceCatalog.ValidHex(model.Accent)) lastValidAccent = model.Accent;
            string accent = model.UseCustomAccent ? lastValidAccent : AppearanceCatalog.Theme(model.Theme).Accent;
            FamilyTheme.Apply(app, model.Theme, light, accent, model.BodyFont, model.HeadingFont, model.TextSize, model.Density == "Compact", model.RoundedCorners);
            ApplyThemeBackground(model.Theme);
            Topmost = model.AlwaysOnTop;
            bool right = model.SidebarSide == "Right";
            string width = model.CompactNavigation ? "78" : Math.Clamp(model.NavigationWidth, 180, 320).ToString(System.Globalization.CultureInfo.InvariantCulture);
            layout.ColumnDefinitions = new(right ? "*," + width : width + ",*");
            Grid.SetColumn(rail, right ? 1 : 0);
            if (layout.Children.Count > 1) Grid.SetColumn(layout.Children[1], right ? 0 : 1);
            BuildRail(); // Rebuilds only when compact navigation changed.
        }
        finally { applyingAppearance = false; }
    }
    private Control ThemesPage()
    {
        var reset = new Button { Content = "Reset appearance preview" }; reset.Click += (_, _) => model.ResetAppearance();
        var licenses = new Button { Content = "Bundled font licenses" }; licenses.Click += (_, _) => UiErrors.Fire(() => ShowFontLicensesAsync());
        var hex = new TextBox { MaxLength = 7, Name = "CustomAccentHex", HorizontalAlignment = HorizontalAlignment.Stretch };
        hex.Bind(TextBox.TextProperty, new Binding(nameof(model.Accent)) { Source = model, Mode = BindingMode.TwoWay });
        Avalonia.Automation.AutomationProperties.SetName(hex, "Custom accent hexadecimal color");
        var rgb = new Grid { ColumnDefinitions = new("*,*,*"), ColumnSpacing = 10 };
        string[] properties = [nameof(model.AccentRed), nameof(model.AccentGreen), nameof(model.AccentBlue)];
        string[] labels = ["Red", "Green", "Blue"];
        for (int i = 0; i < 3; i++) { var control = NumberSetting(labels[i], properties[i], 0, 255); Grid.SetColumn(control, i); rgb.Children.Add(control); }
        var accentFeedback = BoundText(nameof(model.AccentFeedback), model, "muted");
        Avalonia.Automation.AutomationProperties.SetLiveSetting(accentFeedback, Avalonia.Automation.AutomationLiveSetting.Polite);
        return Stack(
            Panel(Stack(Text("Theme & accent", "heading"), LabelChoice("Appearance mode", AppearanceCatalog.Modes, nameof(model.ThemeMode)),
                LabelChoice("Family palette", Preferences.Themes, nameof(model.Theme)),
                BoundCheck("Use a custom accent instead of the palette accent", nameof(model.UseCustomAccent)),
                Text("Custom accent — #RRGGBB", "muted"), hex, rgb, accentFeedback,
                Text("Preview updates immediately. Invalid colors keep the last valid preview and cannot be saved. Text and focus colors are adjusted for contrast.", "muted"))),
            Panel(Stack(Text("Fonts & readability", "heading"), LabelChoice("Body font", AppearanceCatalog.Fonts, nameof(model.BodyFont)),
                LabelChoice("Heading font", AppearanceCatalog.Fonts, nameof(model.HeadingFont)), NumberSetting("Text size", nameof(model.TextSize), 12, 20),
                Text("DegenHub — Bad Decisions. Great Software.", "heading"),
                Text("The quick brown fox jumps over the lazy dog. 0123456789 · Il1 O0 · Install, update and launch.", "muted"),
                Text("Bundled fonts need no installations or downloads. System choices use installed Windows fonts, with a Windows UI fallback.", "muted"), licenses)),
            Panel(Stack(Text("Layout & window", "heading"), LabelChoice("Control spacing", AppearanceCatalog.Densities, nameof(model.Density)),
                BoundCheck("Rounded cards and controls", nameof(model.RoundedCorners)), LabelChoice("Navigation side", ["Left", "Right"], nameof(model.SidebarSide)),
                NumberSetting("Expanded navigation width", nameof(model.NavigationWidth), 180, 320, 10), BoundCheck("Compact navigation", nameof(model.CompactNavigation)),
                BoundCheck("Keep DegenHub above other windows", nameof(model.AlwaysOnTop)), reset,
                Text("Save appearance keeps the preview. Discard restores your saved appearance without changing other settings. App icons retain their original branding, while navigation follows your chosen accent.", "muted"))),
            PaletteSharingControls(), ProfileSharingControls());
    }
    private Control NumberSetting(string label, string property, int minimum, int maximum, int increment = 1)
    {
        var control = new NumericUpDown { Minimum = minimum, Maximum = maximum, Increment = increment, FormatString = "0", HorizontalAlignment = HorizontalAlignment.Stretch };
        control.Bind(NumericUpDown.ValueProperty, new Binding(property) { Source = model, Mode = BindingMode.TwoWay });
        Avalonia.Automation.AutomationProperties.SetName(control, label);
        return Stack(Text(label, "muted"), control);
    }
    public static string FontLicenseFile(string name) => name switch {
        "Atkinson Hyperlegible" => "AtkinsonHyperlegible-OFL.txt", "Source Sans 3" => "SourceSans3-OFL.txt", "IBM Plex Sans" => "IBMPlexSans-OFL.txt",
        "PT Sans" => "PTSans-OFL.txt", "Space Grotesk" => "SpaceGrotesk-OFL.txt",
        "Bowlby One" => "OFL-BowlbyOne.txt", "Rubik Mono One" => "OFL-RubikMonoOne.txt",
        "Bungee" or "Chicle" or "Shrikhand" or "Inter" => "OFL-" + name + ".txt",
        "Barlow" or "Rajdhani" or "Lato" or "Poppins" or "Hind" or "Oxygen" or "Outfit" or "Sora" or "Montserrat" => name + "-OFL.txt",
        _ => throw new ArgumentException("This font has no bundled license file.")
    };
    private async Task ShowFontLicensesAsync()
    {
        var dialog = new Window { Title = "Font licenses — DegenHub", Width = 700, Height = 600, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        var picker = new ComboBox { ItemsSource = AppearanceCatalog.Fonts, SelectedItem = model.BodyFont, HorizontalAlignment = HorizontalAlignment.Stretch };
        var text = new TextBox { IsReadOnly = true, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap };
        void ReadLicense()
        {
            string name = picker.SelectedItem as string ?? "Source Sans 3";
            if (AppearanceCatalog.IsSystemFont(name)) { text.Text = "Windows system fonts are provided by Windows and are not redistributed with DegenHub."; return; }
            try
            {
                using var stream = Avalonia.Platform.AssetLoader.Open(new Uri("avares://DegenHub.App/Assets/Fonts/" + FontLicenseFile(name)));
                if (stream.Length > 16384) throw new InvalidDataException("Font notice exceeds the expected size.");
                using var reader = new StreamReader(stream); text.Text = reader.ReadToEnd();
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException)
            { text.Text = "This notice could not be loaded. Font license files are also included in the release licenses folder."; }
        }
        picker.SelectionChanged += (_, _) => ReadLicense(); ReadLicense();
        var close = new Button { Content = "Close", IsDefault = true, IsCancel = true }; close.Click += (_, _) => dialog.Close();
        var grid = new Grid { RowDefinitions = new("Auto,*,Auto"), RowSpacing = 12, Margin = new(24) };
        grid.Children.Add(picker); Grid.SetRow(text, 1); grid.Children.Add(text); Grid.SetRow(close, 2); grid.Children.Add(close); dialog.Content = grid;
        await dialog.ShowDialog(this);
    }
}
