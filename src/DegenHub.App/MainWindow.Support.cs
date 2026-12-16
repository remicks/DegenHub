using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace DegenHub.App;

public sealed partial class MainWindow
{
    private Button Navigate(string label, string page, string? target = null)
    {
        var button = new Button { Content = label };
        button.Click += (_, _) =>
        {
            model.Page = page;
            if (target is null) return;
            Dispatcher.UIThread.Post(() =>
            {
                var section = pageContent.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == target);
                section?.BringIntoView();
                section?.GetVisualDescendants().OfType<Button>().FirstOrDefault(b => b.IsVisible)?.Focus();
            }, DispatcherPriority.Loaded);
        };
        return button;
    }

    private Button OpenOfficialLink(string label, string url)
    {
        var button = new Button { Content = label };
        ToolTip.SetTip(button, url);
        button.Click += (_, _) =>
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); }
            catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
            { model.Status = "Could not open the link in your browser."; }
        };
        return button;
    }

    private Button DiagnosticsButton(string name)
    {
        var button = new Button { Name = name, Content = "Preview diagnostic report" };
        button.Click += (_, _) => UiErrors.Fire(ShowDiagnosticReportAsync);
        return button;
    }

    private sealed record SupportTopic(string Title, string Body, params Control[] Actions);

    private Control SearchableSupport(string name, string label, params SupportTopic[] topics)
    {
        var search = new TextBox { Name = name, PlaceholderText = label };
        Avalonia.Automation.AutomationProperties.SetName(search, label);
        var results = new StackPanel { Name = name + "Results", Spacing = 12 };
        var count = Text("", "muted");
        Avalonia.Automation.AutomationProperties.SetLiveSetting(count, Avalonia.Automation.AutomationLiveSetting.Polite);
        var sections = topics.Select(topic =>
        {
            var actions = new WrapPanel { ItemSpacing = 8, LineSpacing = 8 };
            foreach (var action in topic.Actions) actions.Children.Add(action);
            return (topic, panel: Panel(Stack(Text(topic.Title, "heading"), Text(topic.Body, "muted"), actions)));
        }).ToArray();
        foreach (var (_, panel) in sections) results.Children.Add(panel);
        void Filter()
        {
            string[] terms = (search.Text ?? "").Split(' ', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            int matches = 0;
            foreach (var (topic, panel) in sections)
            {
                string text = topic.Title + " " + topic.Body + " " + string.Join(" ", topic.Actions.OfType<Button>().Select(b => b.Content));
                panel.IsVisible = terms.All(term => text.Contains(term, StringComparison.OrdinalIgnoreCase));
                if (panel.IsVisible) matches++;
            }
            count.Text = matches == 0 ? "No matching topics. Try another search." : $"{matches} {(matches == 1 ? "topic" : "topics")}";
        }
        search.TextChanged += (_, _) => Filter(); Filter();
        return Stack(search, count, results);
    }

    private Control HelpPage() => SearchableSupport("HelpSearch", "Find a help topic",
        new("Getting started", "Refresh Windows Inventory, then choose an app and release channel. Portable copies are not adopted automatically.",
            CommandButton("Refresh inventory", model.ScanCommand), Navigate("Browse apps", "All Applications")),
        new("Install, repair & troubleshoot", "Close the target app first. Repair needs the exact installed version. Check Downloads for a failed or interrupted operation. Do not bypass unavailable inventory or signature/hash errors.",
            Navigate("Open Downloads activity", "Downloads"), OpenOfficialLink("App management guide", "https://github.com/remicks/DegenHub/blob/main/docs/App-Management.md")),
        new("Updates, channels & publisher trust", "Managed apps use their own release channels. The hub's Beta and Stable channels are separate. The hub's in-app update manifest is signed; the downloaded Windows beta installer is not Authenticode-signed. Never ignore unexpected publisher or checksum errors.",
            Navigate("Check managed app updates", "Updates", "ManagedAppUpdates"), Navigate("Open DegenHub updates", "Updates", "HubUpdates")),
        new("Startup, tray & shortcuts", "Start with Windows and Start in tray are independent. Open once with --tray or click the tray icon to show/hide. F5 checks managed apps; Ctrl+R refreshes inventory; Ctrl+F searches this page; Ctrl+S saves the current Settings or Themes scope; Ctrl+1–9 opens the sidebar pages.",
            Navigate("Open Settings", "Settings"), OpenOfficialLink("Startup and installer guide", "https://github.com/remicks/DegenHub/blob/main/docs/Installer-Experience.md")),
        new("Diagnostics & support", "Review the redacted diagnostic preview before copying or saving. It contains no personal paths, credentials, or raw output, and nothing is uploaded automatically.",
            DiagnosticsButton("HelpDiagnostics"), OpenOfficialLink("Report an issue", "https://github.com/remicks/DegenHub/issues")));

    private Control AboutPage() => Stack(
        Panel(Stack(BrandImage("degenerates-inc.png", 200), Text("DegenHub", "title"),
            Text("Bad Decisions. Great Software.", "gold"), Text("A Degenerates Inc. Project.", "heading"), Text("Version " + DisplayVersion, "muted"))),
        SearchableSupport("AboutSearch", "Find version, licenses or privacy",
            new("Version & releases", "This copy is DegenHub " + DisplayVersion + ". The managed apps have independent releases and remain usable without the hub.",
                Navigate("Open DegenHub updates", "Updates", "HubUpdates"), OpenOfficialLink("Release notes", "https://github.com/remicks/DegenHub/releases")),
            new("Licenses & credits", "Copyright (C) 2026 remicks (Degenerates Inc.). GPL-3.0 code, no warranty. Third-party components and artwork retain their own terms.",
                OpenOfficialLink("Read GPL-3.0 license", "https://github.com/remicks/DegenHub/blob/main/LICENSE"),
                OpenOfficialLink("Third-party notices", "https://github.com/remicks/DegenHub/blob/main/THIRD-PARTY-NOTICES.md")),
            new("Privacy & support", "No telemetry or embedded credentials. Installs, updates, repairs and uninstalls require confirmation. Launch also asks unless DegenHub verifies the exact installed publisher build.",
                Navigate("Open Help", "Help"), DiagnosticsButton("AboutDiagnostics"))));
}
