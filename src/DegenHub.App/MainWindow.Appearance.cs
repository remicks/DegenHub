using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using DegenHub.Core;
namespace DegenHub.App;

public sealed partial class MainWindow
{
    private bool applyingAppearance;
    private string lastValidAccent = "#EAC75F";
    private void ApplicationThemeChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    { if (e.Property.Name == "ActualThemeVariant" && model.ThemeMode == "System") ApplyAppearance(); }
    public static FontFamily ResolveFont(string name)
    {
        if (!AppearanceCatalog.Fonts.Contains(name)) name = "Source Sans 3";
        return name switch {
            "Windows system" => new FontFamily("Segoe UI Variable Text, Segoe UI"),
            "Inter" => new FontFamily("avares://Avalonia.Fonts.Inter/Assets#Inter"),
            _ => new FontFamily("avares://DegenHub.App/Assets/Fonts#" + name)
        };
    }
    private void ApplyAppearance()
    {
        var app = Application.Current;
        if (app is null || applyingAppearance) return;
        applyingAppearance = true;
        try
        {
            app.RequestedThemeVariant = model.ThemeMode switch { "System" => ThemeVariant.Default, "Light" => ThemeVariant.Light, _ => ThemeVariant.Dark };
            bool light = app.ActualThemeVariant == ThemeVariant.Light;
            if (AppearanceCatalog.ValidHex(model.Accent)) lastValidAccent = model.Accent;
            string accent = model.UseCustomAccent ? lastValidAccent : AppearanceCatalog.Theme(model.Theme).Accent;
            var colors = AppearanceCatalog.Brushes(model.Theme, light, accent);
            foreach (var (key, value) in colors) app.Resources[key] = SolidColorBrush.Parse(value);
            app.Resources["BodyFont"] = ResolveFont(model.BodyFont); app.Resources["HeadingFont"] = ResolveFont(model.HeadingFont);
            int size = Math.Clamp(model.TextSize, 12, 20);
            app.Resources["UiFontSize"] = (double)size; app.Resources["HeadingSize"] = size * 1.2857; app.Resources["TitleSize"] = size * 2d;
            app.Resources["SmallFontSize"] = Math.Max(11d, size * .86); app.Resources["IconSize"] = size * 1.2857;
            bool compact = model.Density == "Compact";
            app.Resources["PanelPadding"] = new Thickness(compact ? 12 : 18);
            app.Resources["ControlPadding"] = compact ? new Thickness(10, 6) : new Thickness(14, 10);
            app.Resources["ControlHeight"] = compact ? 32d : 40d;
            app.Resources["CardRadius"] = new CornerRadius(model.RoundedCorners ? 14 : 0);
            app.Resources["ControlRadius"] = new CornerRadius(model.RoundedCorners ? 8 : 0);
            foreach (var fluent in app.Styles.OfType<FluentTheme>())
            {
                fluent.DensityStyle = compact ? DensityStyle.Compact : DensityStyle.Normal;
                foreach (var variant in new[] { ThemeVariant.Dark, ThemeVariant.Light })
                {
                    if (!fluent.Palettes.TryGetValue(variant, out var palette)) fluent.Palettes[variant] = palette = new ColorPaletteResources();
                    palette.Accent = Color.Parse(accent);
                }
            }
            foreach (string suffix in new[] { "", "PointerOver", "Pressed" })
            {
                app.Resources["CheckBoxCheckBackgroundFillChecked" + suffix] = SolidColorBrush.Parse(suffix == "PointerOver" ? colors["AccentHover"] : accent);
                app.Resources["CheckBoxCheckGlyphForegroundChecked" + suffix] = SolidColorBrush.Parse(colors["OnGold"]);
                app.Resources["CheckBoxForegroundChecked" + suffix] = SolidColorBrush.Parse(colors["Ink"]);
            }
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
        var licenses = new Button { Content = "Bundled font licenses" }; licenses.Click += async (_, _) => await ShowFontLicensesAsync();
        var hex = new TextBox { MaxLength = 7, Name = "CustomAccentHex", HorizontalAlignment = HorizontalAlignment.Stretch };
        hex.Bind(TextBox.TextProperty, new Binding(nameof(model.Accent)) { Source = model, Mode = BindingMode.TwoWay });
        Avalonia.Automation.AutomationProperties.SetName(hex, "Custom accent hexadecimal color");
        var rgb = new Grid { ColumnDefinitions = new("*,*,*"), ColumnSpacing = 10 };
        string[] properties = [nameof(model.AccentRed), nameof(model.AccentGreen), nameof(model.AccentBlue)];
        string[] labels = ["Red", "Green", "Blue"];
        for (int i = 0; i < 3; i++) { var control = NumberSetting(labels[i], properties[i], 0, 255); Grid.SetColumn(control, i); rgb.Children.Add(control); }
        return Stack(
            Panel(Stack(Text("Theme & accent", "heading"), LabelChoice("Appearance mode", AppearanceCatalog.Modes, nameof(model.ThemeMode)),
                LabelChoice("Family palette", Preferences.Themes, nameof(model.Theme)),
                BoundCheck("Use a custom accent instead of the palette accent", nameof(model.UseCustomAccent)),
                Text("Custom accent — #RRGGBB", "muted"), hex, rgb,
                Text("Preview updates immediately. Invalid colors keep the last valid preview and cannot be saved. Text and focus colors are adjusted for contrast.", "muted"))),
            Panel(Stack(Text("Fonts & readability", "heading"), LabelChoice("Body font", AppearanceCatalog.Fonts, nameof(model.BodyFont)),
                LabelChoice("Heading font", AppearanceCatalog.Fonts, nameof(model.HeadingFont)), NumberSetting("Text size", nameof(model.TextSize), 12, 20),
                Text("DegenHub — Bad Decisions. Great Software.", "heading"),
                Text("The quick brown fox jumps over the lazy dog. 0123456789 · Il1 O0 · Install, update and launch.", "muted"),
                Text("Fonts are bundled and do not need installation or downloads. Windows system uses the installed Windows UI font.", "muted"), licenses)),
            Panel(Stack(Text("Layout & window", "heading"), LabelChoice("Control spacing", AppearanceCatalog.Densities, nameof(model.Density)),
                BoundCheck("Rounded cards and controls", nameof(model.RoundedCorners)), LabelChoice("Navigation side", ["Left", "Right"], nameof(model.SidebarSide)),
                NumberSetting("Expanded navigation width", nameof(model.NavigationWidth), 180, 320, 10), BoundCheck("Compact navigation", nameof(model.CompactNavigation)),
                BoundCheck("Keep DegenHub above other windows", nameof(model.AlwaysOnTop)), reset,
                Text("Save settings keeps the preview. Discard restores your saved appearance. App icons retain their original branding, while navigation follows your chosen accent.", "muted"))), ProfileSharingControls());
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
        "Barlow" or "Rajdhani" or "Lato" or "Poppins" or "Hind" or "Oxygen" or "Outfit" or "Sora" or "Montserrat" or "Inter" => name + "-OFL.txt",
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
            if (name == "Windows system") { text.Text = "Windows system fonts are provided by Windows and are not redistributed with DegenHub."; return; }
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
