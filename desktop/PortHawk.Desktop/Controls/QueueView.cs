using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using PortHawk.Desktop.Services;

namespace PortHawk.Desktop.Controls;

/// <summary>The transfer queue: each file with its progress, speed and buttons to pause, resume, retry or remove it.</summary>
public sealed class QueueView : Border
{
    internal static readonly DispatcherTimer Ticker = new() { Interval = TimeSpan.FromMilliseconds(300) };
    static QueueView() => Ticker.Start();

    private readonly TransferQueue _q;
    private readonly ListBox _list = new() { Classes = { "queue" }, Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
    private readonly StackPanel _empty;
    private readonly TextBlock _summary = new() { FontSize = 12.5, VerticalAlignment = VerticalAlignment.Center };

    public QueueView(TransferQueue q, bool showToolbar = true)
    {
        _q = q;
        _list.ItemsSource = q.Items;
        _list.ItemTemplate = new FuncDataTemplate<TransferItem>((t, _) => t == null ? new Panel() : new TransferRow(q, t), supportsRecycling: false);
        var head = new TextBlock { Text = "No transfers yet", FontSize = 15, FontWeight = FontWeight.SemiBold, HorizontalAlignment = HorizontalAlignment.Center };
        var sub = new TextBlock { Text = "Uploads and downloads appear here. Drag files between the panes, or double-click a file to send it across.", FontSize = 12.5, TextWrapping = TextWrapping.Wrap, TextAlignment = TextAlignment.Center, MaxWidth = 360 };
        MainWindow.Res(sub, TextBlock.ForegroundProperty, "TextSecondary");
        var icon = new Icon("Transfer", 36) { HorizontalAlignment = HorizontalAlignment.Center, StrokeWidth = 1.5 };
        MainWindow.Res(icon, TextBlock.ForegroundProperty, "TextTertiary");
        _empty = new StackPanel { Spacing = 8, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Children = { icon, head, sub } };
        MainWindow.Res(_summary, TextBlock.ForegroundProperty, "TextSecondary");

        var bar = new DockPanel { Margin = new Thickness(10, 6), LastChildFill = false };
        bar.Children.Add(_summary);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        DockPanel.SetDock(buttons, Dock.Right);
        buttons.Children.Add(Btn("Pause", "Pause all", q.PauseAll));
        buttons.Children.Add(Btn("Play", "Resume all", q.ResumeAll));
        buttons.Children.Add(Btn("Retry", "Retry failed", q.RetryFailed));
        buttons.Children.Add(Btn("Check", "Clear finished", q.ClearFinished));
        bar.Children.Add(buttons);
        bar.IsVisible = showToolbar;
        var barBorder = new Border { Child = bar, BorderThickness = new Thickness(0, 0, 0, 1), IsVisible = showToolbar };
        MainWindow.Res(barBorder, Border.BorderBrushProperty, "Border");

        var dock = new DockPanel();
        DockPanel.SetDock(barBorder, Dock.Top);
        dock.Children.Add(barBorder);
        dock.Children.Add(new Panel { Children = { _list, _empty } });
        Child = dock;
        MainWindow.Res(this, BackgroundProperty, "Surface");
        Ticker.Tick += (_, _) => Update();
        Update();
    }

    private static Button Btn(string icon, string text, Action run)
    {
        var b = new Button
        {
            Classes = { "flat" }, Padding = new Thickness(8, 4),
            Content = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { new Icon(icon, 14) { VerticalAlignment = VerticalAlignment.Center }, new TextBlock { Text = text, FontSize = 12.5 } } },
        };
        b.Click += (_, _) => run();
        return b;
    }

    private void Update()
    {
        _empty.IsVisible = _q.Items.Count == 0;
        int active = _q.Active, done = _q.Items.Count(i => i.State == TransferState.Done), failed = _q.Items.Count(i => i.State == TransferState.Failed);
        var parts = new List<string>();
        if (active > 0) parts.Add($"{active} in progress");
        if (done > 0) parts.Add($"{done} done");
        if (failed > 0) parts.Add($"{failed} failed");
        var speed = _q.TotalSpeed;
        if (speed > 0) parts.Add(Format.Size((long)speed) + "/s");
        _summary.Text = parts.Count == 0 ? "Queue is empty" : string.Join(" · ", parts);
    }
}

/// <summary>One row of the queue; refreshes itself while it's on screen.</summary>
public sealed class TransferRow : Border
{
    private readonly TransferQueue _q;
    private readonly TransferItem _t;
    private readonly TextBlock _status = new() { FontSize = 12, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly ProgressBar _bar = new() { Classes = { "transfer" }, Minimum = 0, Maximum = 1 };
    private readonly Button _pause, _cancel;
    private readonly Icon _pauseIcon = new("Pause", 14);
    private TransferState _last = (TransferState)(-1);

    public TransferRow(TransferQueue q, TransferItem t)
    {
        _q = q; _t = t;
        Padding = new Thickness(12, 8);
        var icon = new Icon(t.Dir == TransferDir.Upload ? "Upload" : "Download", 18) { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0) };
        MainWindow.Res(icon, TextBlock.ForegroundProperty, "Accent");
        var name = new TextBlock { Text = t.Name, FontWeight = FontWeight.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
        var route = new TextBlock { Text = $"{t.From}  →  {t.To}", FontSize = 11.5, TextTrimming = TextTrimming.CharacterEllipsis };
        MainWindow.Res(route, TextBlock.ForegroundProperty, "TextTertiary");
        MainWindow.Res(_status, TextBlock.ForegroundProperty, "TextSecondary");
        ToolTip.SetTip(route, $"{t.From}\n→ {t.To}");

        _pause = new Button { Classes = { "flat", "tool" }, Width = 28, Height = 28, Content = _pauseIcon };
        _pause.Click += (_, _) =>
        {
            if (_t.State is TransferState.Running or TransferState.Queued) _q.Pause(_t); else _q.Resume(_t);
            Update();
        };
        _cancel = new Button { Classes = { "flat", "tool" }, Width = 28, Height = 28, Content = new Icon("Close", 14) };
        _cancel.Click += (_, _) => { if (_t.IsFinished || _t.State == TransferState.Paused) _q.Remove(_t); else _q.Cancel(_t); Update(); };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 0), Children = { _pause, _cancel } };

        var text = new StackPanel { Spacing = 3, Children = { name, route, _bar, _status } };
        var dock = new DockPanel();
        DockPanel.SetDock(icon, Dock.Left);
        DockPanel.SetDock(buttons, Dock.Right);
        dock.Children.Add(icon);
        dock.Children.Add(buttons);
        dock.Children.Add(text);
        Child = dock;
        Update();
        AttachedToVisualTree += (_, _) => QueueView.Ticker.Tick += Tick;
        DetachedFromVisualTree += (_, _) => QueueView.Ticker.Tick -= Tick;
    }

    private void Tick(object? sender, EventArgs e) => Update();

    private void Update()
    {
        _bar.Value = _t.Fraction;
        long done = Interlocked.Read(ref _t.Transferred);
        string sizes = _t.Size > 0 ? $"{Format.Size(done)} of {Format.Size(_t.Size)}" : Format.Size(done);
        _status.Text = _t.State switch
        {
            TransferState.Queued => "Waiting…",
            TransferState.Running => _t.Size > 0 && done == 0 ? "Starting…" :
                $"{_t.Fraction * 100:0}% · {sizes}" + (_t.Speed > 0 ? $" · {Format.Size((long)_t.Speed)}/s" + Eta() : ""),
            TransferState.Paused => $"Paused · {sizes}",
            TransferState.Done => $"Done · {Format.Size(_t.Size)}" + (_t.Finished is { } f ? $" · {f:h:mm tt}" : ""),
            TransferState.Skipped => $"Skipped — {_t.Error}",
            TransferState.Failed => $"Failed — {_t.Error}",
            TransferState.Cancelled => "Cancelled",
            _ => "",
        };
        if (_t.State != _last)
        {
            _last = _t.State;
            string key = _t.State switch { TransferState.Failed => "Danger", TransferState.Done => "Success", TransferState.Paused or TransferState.Skipped => "Warning", _ => "Accent" };
            MainWindow.Res(_bar, ProgressBar.ForegroundProperty, key);
            if (_t.State is TransferState.Failed or TransferState.Done or TransferState.Skipped) MainWindow.Res(_status, TextBlock.ForegroundProperty, key);
            else MainWindow.Res(_status, TextBlock.ForegroundProperty, "TextSecondary");
            _pause.IsVisible = _t.State is TransferState.Running or TransferState.Queued or TransferState.Paused or TransferState.Failed or TransferState.Cancelled;
            _pauseIcon.Kind = _t.State switch { TransferState.Running or TransferState.Queued => "Pause", TransferState.Paused => "Play", _ => "Retry" };
            ToolTip.SetTip(_pause, _t.State switch { TransferState.Running or TransferState.Queued => "Pause", TransferState.Paused => "Resume", _ => "Retry" });
            ToolTip.SetTip(_cancel, _t.IsFinished || _t.State == TransferState.Paused ? "Remove from the list" : "Cancel");
        }
    }

    private string Eta()
    {
        if (_t.Speed <= 0 || _t.Size <= 0) return "";
        var left = (_t.Size - Interlocked.Read(ref _t.Transferred)) / _t.Speed;
        return left > 1 ? $" · {Format.Duration(left)} left" : "";
    }
}
