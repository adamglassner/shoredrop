using System.Reflection;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using PortHawk.Desktop.Controls;

namespace PortHawk.Desktop.Dialogs;

public enum MessageKind { Info, Warning, Error, Question, Security }

/// <summary>PortHawk's message boxes, drawn in the app's own colours so they match light, dark and Hawkline.</summary>
public sealed class MessageDialog : Window
{
    /// <summary>The self-test answers dialogs itself: given the message, returns the button index.</summary>
    public static Func<string, int>? AutoAnswer { get; set; }
    /// <summary>The self-test's answers to text prompts (null cancels).</summary>
    public static Func<string, string?>? AutoText { get; set; }
    public static readonly List<string> Shown = new();

    private int _result;

    internal MessageDialog(string title, string text, MessageKind kind, string[] buttons, int defaultIndex, int cancelIndex, Control? extra = null, string? detail = null)
    {
        Title = title;
        _result = cancelIndex;
        SizeToContent = SizeToContent.WidthAndHeight;
        CanResize = false;
        MinWidth = 400;
        MaxWidth = 580;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        MainWindow.Res(this, BackgroundProperty, "DialogBg");

        string icon = kind switch
        {
            MessageKind.Warning or MessageKind.Error => "Warning", MessageKind.Question => "Help", MessageKind.Security => "Shield", _ => "Info",
        };
        var glyphBg = new Border
        {
            Width = 44, Height = 44, CornerRadius = new CornerRadius(12), VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 16, 0),
            Child = new Icon(icon, 22) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center },
        };
        var (bg, fg) = kind switch
        {
            MessageKind.Error => ("DangerSoft", "Danger"),
            MessageKind.Warning => ("WarningSoft", "Warning"),
            _ => ("AccentSoft", "Accent"),
        };
        MainWindow.Res(glyphBg, Border.BackgroundProperty, bg);
        MainWindow.Res(glyphBg.Child, TextBlock.ForegroundProperty, fg);

        var body = new StackPanel { Spacing = 10 };
        body.Children.Add(new TextBlock { Text = title, FontSize = 16, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap, MaxWidth = 460 });
        body.Children.Add(new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = 13.5, MaxWidth = 460, LineHeight = 20 });
        if (detail != null)
        {
            var d = new SelectableTextBlock { Text = detail, TextWrapping = TextWrapping.Wrap, FontSize = 12, FontFamily = new FontFamily("Menlo, DejaVu Sans Mono, Consolas, monospace"), MaxWidth = 460 };
            var box = new Border { Child = d, Padding = new Thickness(10, 8), CornerRadius = new CornerRadius(8) };
            MainWindow.Res(box, Border.BackgroundProperty, "Surface2");
            body.Children.Add(box);
        }
        if (extra != null) body.Children.Add(extra);

        var row = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 22, 0, 0) };
        for (int i = 0; i < buttons.Length; i++)
        {
            int index = i;
            var b = new Button { Content = buttons[i], MinWidth = 92, HorizontalContentAlignment = HorizontalAlignment.Center, IsDefault = i == defaultIndex, IsCancel = i == cancelIndex };
            b.Classes.Add(i == defaultIndex ? "primary" : "card");
            b.Click += (_, _) => { _result = index; Close(); };
            row.Children.Add(b);
        }

        var dock = new DockPanel { Margin = new Thickness(24, 22, 24, 20) };
        DockPanel.SetDock(row, Dock.Bottom);
        dock.Children.Add(row);
        DockPanel.SetDock(glyphBg, Dock.Left);
        dock.Children.Add(glyphBg);
        dock.Children.Add(body);
        Content = dock;
    }

    private static async Task<int> Run(Window owner, string title, string text, MessageKind kind, string[] buttons, int defaultIndex, int cancelIndex, Control? extra = null, string? detail = null)
    {
        Shown.Add(text);
        if (AutoAnswer != null) return AutoAnswer(text);
        var d = new MessageDialog(title, text, kind, buttons, defaultIndex, cancelIndex, extra, detail);
        await d.ShowDialog(owner);
        return d._result;
    }

    public static Task Show(Window owner, string title, string text, MessageKind kind = MessageKind.Info, string? detail = null) =>
        Run(owner, title, text, kind, new[] { "OK" }, 0, 0, null, detail);

    public static Task<int> Ask(Window owner, string title, string text, string[] buttons, int defaultIndex, int cancelIndex, MessageKind kind = MessageKind.Question, string? detail = null) =>
        Run(owner, title, text, kind, buttons, defaultIndex, cancelIndex, null, detail);

    public static Task<int> AskWith(Window owner, string title, string text, Control extra, string[] buttons, int defaultIndex, int cancelIndex, MessageKind kind = MessageKind.Question) =>
        Run(owner, title, text, kind, buttons, defaultIndex, cancelIndex, extra);

    /// <summary>A one-line question (new folder name, rename…). Null if cancelled.</summary>
    public static async Task<string?> Prompt(Window owner, string title, string text, string initial = "", string ok = "OK", bool password = false, int selectLength = -1)
    {
        Shown.Add(text);
        if (AutoText != null) return AutoText(text);
        var box = new TextBox { Text = initial, MinWidth = 360 };
        if (password) box.PasswordChar = '•';
        var d = new MessageDialog(title, text, MessageKind.Question, new[] { ok, "Cancel" }, 0, 1, box);
        d.Opened += (_, _) =>
        {
            box.Focus();
            box.SelectionStart = 0;
            box.SelectionEnd = selectLength >= 0 ? selectLength : initial.Length;
        };
        await d.ShowDialog(owner);
        return d._result == 0 ? box.Text ?? "" : null;
    }

    public static string Changelog()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("CHANGELOG-desktop.md");
        return s == null ? "" : new StreamReader(s).ReadToEnd();
    }

    public static Task ShowChangelog(Window owner)
    {
        var notes = new ScrollViewer
        {
            MaxHeight = 380, Width = 460,
            Content = new SelectableTextBlock { Text = Changelog(), TextWrapping = TextWrapping.Wrap, FontSize = 13 },
        };
        return Run(owner, "What's new in PortHawk", $"PortHawk {App.Version} for {App.PlatformName}", MessageKind.Info, new[] { "Close" }, 0, 0, notes);
    }
}
