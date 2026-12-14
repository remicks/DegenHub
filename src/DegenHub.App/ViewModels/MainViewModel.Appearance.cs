using CommunityToolkit.Mvvm.ComponentModel;
using DegenHub.Core;
namespace DegenHub.App.ViewModels;

public partial class MainViewModel
{
    private bool syncingAccent;
    [ObservableProperty] private string themeMode = "Dark";
    [ObservableProperty] private bool useCustomAccent;
    [ObservableProperty] private string bodyFont = "Source Sans 3";
    [ObservableProperty] private string headingFont = "Outfit";
    [ObservableProperty] private int textSize = 14;
    [ObservableProperty] private string density = "Comfortable";
    [ObservableProperty] private bool roundedCorners = true;
    [ObservableProperty] private bool alwaysOnTop;
    [ObservableProperty] private int navigationWidth = 230;
    [ObservableProperty] private int accentRed = 234;
    [ObservableProperty] private int accentGreen = 199;
    [ObservableProperty] private int accentBlue = 95;
    public bool AccentIsValid => AppearanceCatalog.ValidHex(Accent) && AccentRed is >= 0 and <= 255 &&
        AccentGreen is >= 0 and <= 255 && AccentBlue is >= 0 and <= 255 &&
        AppearanceCatalog.Rgb(AccentRed, AccentGreen, AccentBlue) == Accent.ToUpperInvariant();
    public string AccentFeedback => !UseCustomAccent ? "Using the selected palette accent." :
        AccentIsValid ? "Custom accent is ready to save." : "Enter # followed by six hex digits, or adjust RGB to match. The last valid color stays on screen.";
    private bool AppearanceIsDirty => UseCustomAccent && !AccentIsValid || ThemeMode != saved.ThemeMode || UseCustomAccent != (saved.UseCustomAccent ?? saved.Accent != "#EAC75F") ||
        BodyFont != saved.BodyFont || HeadingFont != saved.HeadingFont || TextSize != saved.TextSize || Density != saved.Density ||
        RoundedCorners != saved.RoundedCorners || AlwaysOnTop != saved.AlwaysOnTop || NavigationWidth != saved.NavigationWidth;
    partial void OnThemeModeChanged(string value)
    {
        if (!loading && (Theme == "Light" && value != "Light" || Theme is "Dark" or "AMOLED Black" && value != "Dark")) Theme = "Degenerates Gold";
        ChangedAppearance();
    }
    partial void OnUseCustomAccentChanged(bool value)
    {
        if (!loading && !syncingAccent && !value) SetPresetAccent();
        ChangedAppearance();
    }
    partial void OnBodyFontChanged(string value) => ChangedAppearance();
    partial void OnHeadingFontChanged(string value) => ChangedAppearance();
    partial void OnTextSizeChanged(int value) => ChangedAppearance();
    partial void OnDensityChanged(string value) => ChangedAppearance();
    partial void OnRoundedCornersChanged(bool value) => ChangedAppearance();
    partial void OnAlwaysOnTopChanged(bool value) => ChangedAppearance();
    partial void OnNavigationWidthChanged(int value) => ChangedAppearance();
    partial void OnAccentRedChanged(int value) => SetRgbAccent();
    partial void OnAccentGreenChanged(int value) => SetRgbAccent();
    partial void OnAccentBlueChanged(int value) => SetRgbAccent();
    private void SetRgbAccent()
    {
        if (!syncingAccent && !loading && AccentRed is >= 0 and <= 255 && AccentGreen is >= 0 and <= 255 && AccentBlue is >= 0 and <= 255)
            Accent = AppearanceCatalog.Rgb(AccentRed, AccentGreen, AccentBlue);
        OnPropertyChanged(nameof(AccentFeedback));
    }
    private void SetPresetAccent()
    {
        syncingAccent = true;
        try { Accent = AppearanceCatalog.Theme(Theme).Accent; SyncRgb(); }
        finally { syncingAccent = false; }
    }
    private void SyncRgb()
    {
        if (!AppearanceCatalog.ValidHex(Accent)) return;
        bool previous = syncingAccent; syncingAccent = true;
        try { var rgb = AppearanceCatalog.Components(Accent); AccentRed = rgb.Red; AccentGreen = rgb.Green; AccentBlue = rgb.Blue; }
        finally { syncingAccent = previous; }
    }
    private void ApplyAppearancePreferences(Preferences value)
    {
        ThemeMode = value.ThemeMode; BodyFont = value.BodyFont; HeadingFont = value.HeadingFont; TextSize = value.TextSize;
        Density = value.Density; RoundedCorners = value.RoundedCorners; AlwaysOnTop = value.AlwaysOnTop; NavigationWidth = value.NavigationWidth;
        UseCustomAccent = value.UseCustomAccent ?? value.Accent != "#EAC75F"; SyncRgb();
    }
    public void ResetAppearance()
    {
        var value = new Preferences().Validate(); loading = true;
        try { Theme = value.Theme; Accent = value.Accent; SidebarSide = value.SidebarSide; CompactNavigation = value.CompactNavigation; ApplyAppearancePreferences(value); }
        finally { loading = false; }
        ChangedAppearance();
    }
}
