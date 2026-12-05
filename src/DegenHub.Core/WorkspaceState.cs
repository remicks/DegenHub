namespace DegenHub.Core;

public sealed record WindowPlacement(int X, int Y, double Width, double Height, double Scale = 1, bool Maximized = false);
public sealed record DisplayWorkArea(int X, int Y, int Width, int Height, double Scale);
public sealed record WorkspaceState
{
    public int SchemaVersion { get; init; } = 1;
    public WindowPlacement? Window { get; init; }
    public string Page { get; init; } = "Home";
    public string Filter { get; init; } = "All";
    public string Sort { get; init; } = "Name";
    public static readonly string[] Pages = ["Home", "All Applications", "Installed", "Updates", "Downloads", "Settings", "Themes", "Help", "About"];
    public static readonly string[] Filters = ["All", "Detected", "Not detected", "Updates"];
    public static readonly string[] Sorts = ["Name", "Detected first", "Updates first"];
    public WorkspaceState Validate()
    {
        if (SchemaVersion != 1 || !Pages.Contains(Page) || !Filters.Contains(Filter) || !Sorts.Contains(Sort) ||
            Window is { } w && (w.X is < -1000000 or > 1000000 || w.Y is < -1000000 or > 1000000 ||
                !double.IsFinite(w.Width) || !double.IsFinite(w.Height) || !double.IsFinite(w.Scale) ||
                w.Width is < 100 or > 20000 || w.Height is < 100 or > 20000 || w.Scale is < .5 or > 8))
            throw new InvalidDataException("Unsupported window or view state.");
        return this;
    }
    public static WindowPlacement Fit(WindowPlacement saved, IReadOnlyList<DisplayWorkArea> screens)
    {
        (new WorkspaceState { Window = saved }).Validate();
        if (screens.Count == 0 || screens.Any(s => s.Width <= 0 || s.Height <= 0 || !double.IsFinite(s.Scale) || s.Scale is < .5 or > 8))
            throw new InvalidDataException("Display work areas are unavailable.");
        double Overlap(DisplayWorkArea s) => Math.Max(0, Math.Min(s.X + (double)s.Width, saved.X + saved.Width * saved.Scale) - Math.Max(s.X, saved.X)) *
            Math.Max(0, Math.Min(s.Y + (double)s.Height, saved.Y + saved.Height * saved.Scale) - Math.Max(s.Y, saved.Y));
        var screen = screens.OrderByDescending(Overlap).First();
        double availableWidth = Math.Max(100, screen.Width / screen.Scale - 32), availableHeight = Math.Max(100, screen.Height / screen.Scale - 32);
        double width = Math.Clamp(saved.Width, Math.Min(800, availableWidth), availableWidth);
        double height = Math.Clamp(saved.Height, Math.Min(560, availableHeight), availableHeight);
        int x = (int)Math.Clamp(saved.X, screen.X, Math.Max(screen.X, screen.X + screen.Width - Math.Ceiling(width * screen.Scale)));
        int y = (int)Math.Clamp(saved.Y, screen.Y, Math.Max(screen.Y, screen.Y + screen.Height - Math.Ceiling(height * screen.Scale)));
        return new(x, y, width, height, screen.Scale, saved.Maximized);
    }
}
public interface IWorkspaceStore
{
    Task<WorkspaceState?> LoadAsync(CancellationToken token);
    Task SaveAsync(WorkspaceState state, CancellationToken token);
    Task ClearAsync(CancellationToken token);
}
