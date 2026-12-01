using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;
using Avalonia.Threading;
using PortHawk.Desktop.Services;

namespace PortHawk.Desktop.Controls;

/// <summary>The activity log, newest at the bottom; passwords never appear here.</summary>
public sealed class LogView : Border
{
    private readonly ActivityLog _log;
    private readonly ListBox _list = new() { Classes = { "log" }, Background = Brushes.Transparent, BorderThickness = new Thickness(0), SelectionMode = SelectionMode.Multiple, Padding = new Thickness(0, 6) };
    private int _shown = -1;

    private static readonly FontFamily Mono = new("Menlo, DejaVu Sans Mono, Consolas, monospace");

    public LogView(ActivityLog log)
    {
        _log = log;
        MainWindow.Res(this, BackgroundProperty, "Surface");
        _list.ItemTemplate = new FuncDataTemplate<LogEntry>((e, _) => e == null ? new Panel() : Line(e), supportsRecycling: false);
        Child = _list;
        QueueView.Ticker.Tick += (_, _) => Update();
        Update();
    }

    private static Control Line(LogEntry e)
    {
        var time = new TextBlock { Text = e.Time.ToString("h:mm:ss tt"), FontFamily = Mono, FontSize = 11.5, Width = 92 };
        MainWindow.Res(time, TextBlock.ForegroundProperty, "TextTertiary");
        var text = new TextBlock { Text = e.Kind switch { LogKind.Command => "› " + e.Text, LogKind.Response => "‹ " + e.Text, _ => e.Text }, FontFamily = Mono, FontSize = 11.5, TextWrapping = TextWrapping.Wrap };
        MainWindow.Res(text, TextBlock.ForegroundProperty, e.Kind switch
        {
            LogKind.Error => "Danger", LogKind.Warning => "Warning", LogKind.Success => "Success", LogKind.Command => "Info", LogKind.Response => "TextSecondary", _ => "Text",
        });
        var d = new DockPanel { Margin = new Thickness(4, 0) };
        DockPanel.SetDock(time, Dock.Left);
        d.Children.Add(time);
        d.Children.Add(text);
        return d;
    }

    public string SelectedText() => string.Join("\n", (_list.SelectedItems?.Cast<LogEntry>() ?? Enumerable.Empty<LogEntry>()).Select(e => $"{e.Time:h:mm:ss tt}  {e.Text}"));

    private void Update()
    {
        if (_log.Version == _shown) return;
        _shown = _log.Version;
        var items = _log.Snapshot();
        _list.ItemsSource = items;
        if (items.Count > 0) Dispatcher.UIThread.Post(() => _list.ScrollIntoView(items.Count - 1), DispatcherPriority.Background);
    }
}
