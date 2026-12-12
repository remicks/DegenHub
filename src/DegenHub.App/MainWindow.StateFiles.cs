using Avalonia.Controls;
using Avalonia.Data;
using DegenHub.Core;
namespace DegenHub.App;

public sealed partial class MainWindow
{
    /// <summary>A button shown only while <paramref name="flag"/> reports an unreadable file. It asks first when <paramref name="warning"/> is given.</summary>
    private Button SetAsideButton(StateFile file, string label, string flag, string? warning = null)
    {
        var button = new Button { Content = label, Name = "SetAside" + file };
        button.Bind(IsVisibleProperty, new Binding(flag) { Source = model });
        button.Click += (_, _) => UiErrors.Fire(async () =>
        {
            if (warning is not null && !await ConfirmSelfUpdateOnUiAsync(label + "?", warning, label, "DegenHub")) return;
            await model.SetAsideStateFileAsync(file);
        });
        return button;
    }
}
