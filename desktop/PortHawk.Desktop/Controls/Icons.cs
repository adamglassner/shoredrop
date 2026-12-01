using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Media;

namespace PortHawk.Desktop.Controls;

/// <summary>
/// A line icon drawn in the text colour around it (so it follows light/dark mode, hover and disabled states).
/// The shapes are Lucide icons (ISC licence, https://lucide.dev), on a 24×24 grid with 2-pixel strokes.
/// </summary>
public sealed class Icon : Control
{
    public static readonly StyledProperty<string> KindProperty = AvaloniaProperty.Register<Icon, string>(nameof(Kind), "");
    public static readonly StyledProperty<double> StrokeWidthProperty = AvaloniaProperty.Register<Icon, double>(nameof(StrokeWidth), 2);

    public string Kind { get => GetValue(KindProperty); set => SetValue(KindProperty, value); }
    public double StrokeWidth { get => GetValue(StrokeWidthProperty); set => SetValue(StrokeWidthProperty, value); }

    static Icon()
    {
        AffectsRender<Icon>(KindProperty, StrokeWidthProperty, TextElement.ForegroundProperty);
        IsHitTestVisibleProperty.OverrideDefaultValue<Icon>(false);
    }

    public Icon() { Width = 16; Height = 16; }

    public Icon(string kind, double size = 16) : this() { Kind = kind; Width = size; Height = size; }

    public override void Render(DrawingContext context)
    {
        var geometry = Icons.Get(Kind);
        if (geometry == null || Bounds.Width <= 0) return;
        var brush = TextElement.GetForeground(this) ?? Brushes.Gray;
        double scale = Math.Min(Bounds.Width, Bounds.Height) / 24.0;
        var pen = new Pen(brush, StrokeWidth, lineCap: PenLineCap.Round, lineJoin: PenLineJoin.Round);
        using (context.PushTransform(Matrix.CreateScale(scale, scale)))
            context.DrawGeometry(null, pen, geometry);
    }
}

public static class Icons
{
    private static readonly Dictionary<string, Geometry?> Cache = new();

    public static Geometry? Get(string name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (Cache.TryGetValue(name, out var g)) return g;
        g = Data.TryGetValue(name, out var d) ? Geometry.Parse(Normalize(d)) : null;
        Cache[name] = g;
        return g;
    }

    public static bool Has(string name) => Data.ContainsKey(name);
    public static IEnumerable<string> Names => Data.Keys;

    /// <summary>Lucide's compact SVG path data ("a2 2 0 0 1-2-2", ".5.5") spaced out for Avalonia's parser.</summary>
    private static string Normalize(string d) =>
        string.Join(" ", System.Text.RegularExpressions.Regex.Matches(d, @"[A-Za-z]|-?(?:\d+\.?\d*|\.\d+)(?:[eE][-+]?\d+)?").Select(m => m.Value));

    private static readonly Dictionary<string, string> Data = new()
    {
        ["New"] = "M 6 22 a 2 2 0 0 1 -2 -2 V 4 a 2 2 0 0 1 2 -2 h 8 a 2.4 2.4 0 0 1 1.704 .706 l 3.588 3.588 A 2.4 2.4 0 0 1 20 8 v 12 a 2 2 0 0 1 -2 2 z M 14 2 v 5 a 1 1 0 0 0 1 1 h 5 M 9 15 h 6 M 12 18 v -6",
        ["Open"] = "M 6 14 l 1.5 -2.9 A 2 2 0 0 1 9.24 10 H 20 a 2 2 0 0 1 1.94 2.5 l -1.54 6 a 2 2 0 0 1 -1.95 1.5 H 4 a 2 2 0 0 1 -2 -2 V 5 a 2 2 0 0 1 2 -2 h 3.9 a 2 2 0 0 1 1.69 .9 l .81 1.2 a 2 2 0 0 0 1.67 .9 H 18 a 2 2 0 0 1 2 2 v 2",
        ["Save"] = "M 15.2 3 a 2 2 0 0 1 1.4 .6 l 3.8 3.8 a 2 2 0 0 1 .6 1.4 V 19 a 2 2 0 0 1 -2 2 H 5 a 2 2 0 0 1 -2 -2 V 5 a 2 2 0 0 1 2 -2 z M 17 21 v -7 a 1 1 0 0 0 -1 -1 H 8 a 1 1 0 0 0 -1 1 v 7 M 7 3 v 4 a 1 1 0 0 0 1 1 h 7",
        ["Print"] = "M 6 18 H 4 a 2 2 0 0 1 -2 -2 v -5 a 2 2 0 0 1 2 -2 h 16 a 2 2 0 0 1 2 2 v 5 a 2 2 0 0 1 -2 2 h -2 M 6 9 V 3 a 1 1 0 0 1 1 -1 h 10 a 1 1 0 0 1 1 1 v 6 M 7 14 H 17 A 1 1 0 0 1 18 15 V 21 A 1 1 0 0 1 17 22 H 7 A 1 1 0 0 1 6 21 V 15 A 1 1 0 0 1 7 14 Z",
        ["Undo"] = "M 9 14 4 9 l 5 -5 M 4 9 h 10.5 a 5.5 5.5 0 0 1 5.5 5.5 a 5.5 5.5 0 0 1 -5.5 5.5 H 11",
        ["Redo"] = "M 15 14 l 5 -5 -5 -5 M 20 9 H 9.5 A 5.5 5.5 0 0 0 4 14.5 A 5.5 5.5 0 0 0 9.5 20 H 13",
        ["Cut"] = "M 3 6 A 3 3 0 1 0 9 6 A 3 3 0 1 0 3 6 Z M 8.12 8.12 12 12 M 20 4 8.12 15.88 M 3 18 A 3 3 0 1 0 9 18 A 3 3 0 1 0 3 18 Z M 14.8 14.8 20 20",
        ["Copy"] = "M 10 8 H 20 A 2 2 0 0 1 22 10 V 20 A 2 2 0 0 1 20 22 H 10 A 2 2 0 0 1 8 20 V 10 A 2 2 0 0 1 10 8 Z M 4 16 c -1.1 0 -2 -.9 -2 -2 V 4 c 0 -1.1 .9 -2 2 -2 h 10 c 1.1 0 2 .9 2 2",
        ["Paste"] = "M 12 14 h 8 M 16 4 h 2 a 2 2 0 0 1 2 2 v 2.37 M 17 17 l 3 -3 -3 -3 M 8 4 H 6 a 2 2 0 0 0 -2 2 v 14 a 2 2 0 0 0 2 2 h 12 a 2 2 0 0 0 2 -2 v -.37 M 9 2 H 15 A 1 1 0 0 1 16 3 V 5 A 1 1 0 0 1 15 6 H 9 A 1 1 0 0 1 8 5 V 3 A 1 1 0 0 1 9 2 Z",
        ["Find"] = "M 21 21 l -4.34 -4.34 M 3 11 A 8 8 0 1 0 19 11 A 8 8 0 1 0 3 11 Z",
        ["Replace"] = "M 14 4 a 1 1 0 0 1 1 -1 M 15 10 a 1 1 0 0 1 -1 -1 M 21 4 a 1 1 0 0 0 -1 -1 M 21 9 a 1 1 0 0 1 -1 1 M 3 7 l 3 3 3 -3 M 6 10 V 5 a 2 2 0 0 1 2 -2 h 2 M 4 14 H 9 A 1 1 0 0 1 10 15 V 20 A 1 1 0 0 1 9 21 H 4 A 1 1 0 0 1 3 20 V 15 A 1 1 0 0 1 4 14 Z",
        ["Bold"] = "M 6 12 h 9 a 4 4 0 0 1 0 8 H 7 a 1 1 0 0 1 -1 -1 V 5 a 1 1 0 0 1 1 -1 h 7 a 4 4 0 0 1 0 8",
        ["Minus"] = "M 5 12 h 14",
        ["Font"] = "M 12 4 v 16 M 4 7 V 5 a 1 1 0 0 1 1 -1 h 14 a 1 1 0 0 1 1 1 v 2 M 9 20 h 6",
        ["Italic"] = "M 19 4 L 10 4 M 14 20 L 5 20 M 15 4 L 9 20",
        ["Underline"] = "M 6 4 v 6 a 6 6 0 0 0 12 0 V 4 M 4 20 L 20 20",
        ["Strike"] = "M 16 4 H 9 a 3 3 0 0 0 -2.83 4 M 14 12 a 4 4 0 0 1 0 8 H 6 M 4 12 L 20 12",
        ["TextColor"] = "M 4 20 h 16 M 6 16 l 6 -12 6 12 M 8 12 h 8",
        ["Highlight"] = "M 9 11 l -6 6 v 3 h 9 l 3 -3 M 22 12 l -4.6 4.6 a 2 2 0 0 1 -2.8 0 l -5.2 -5.2 a 2 2 0 0 1 0 -2.8 L 14 4",
        ["Bullets"] = "M 3 5 h .01 M 3 12 h .01 M 3 19 h .01 M 8 5 h 13 M 8 12 h 13 M 8 19 h 13",
        ["Numbering"] = "M 11 5 h 10 M 11 12 h 10 M 11 19 h 10 M 4 4 h 1 v 5 M 4 9 h 2 M 6.5 20 H 3.4 c 0 -1 2.6 -1.925 2.6 -3.5 a 1.5 1.5 0 0 0 -2.6 -1.02",
        ["AlignLeft"] = "M 21 5 H 3 M 15 12 H 3 M 17 19 H 3",
        ["AlignCenter"] = "M 21 5 H 3 M 17 12 H 7 M 19 19 H 5",
        ["AlignRight"] = "M 21 5 H 3 M 21 12 H 9 M 21 19 H 7",
        ["Justify"] = "M 3 5 h 18 M 3 12 h 18 M 3 19 h 18",
        ["Link"] = "M 11 6 l 1.5 -1.5 a 5 5 0 0 1 8.415 3.51 A 5 5 0 0 1 19.5 11.5 L 18 13 M 13 18 l -1.5 1.5 a 5 5 0 0 1 -8.415 -3.51 A 5 5 0 0 1 4.5 12.5 L 6 11 M 9 15 l 6 -6",
        ["Picture"] = "M 5 3 H 19 A 2 2 0 0 1 21 5 V 19 A 2 2 0 0 1 19 21 H 5 A 2 2 0 0 1 3 19 V 5 A 2 2 0 0 1 5 3 Z M 7 9 A 2 2 0 1 0 11 9 A 2 2 0 1 0 7 9 Z M 21 15 l -3.086 -3.086 a 2 2 0 0 0 -2.828 0 L 6 21",
        ["DateTime"] = "M 16 2 v 3 M 17 15.5 v 1.7 l 1 .625 M 21 8.936 V 5 a 2 2 0 0 0 -2 -2 H 5 a 2 2 0 0 0 -2 2 v 14 a 2 2 0 0 0 2 2 h 3.935 M 3 9 h 9.873 M 8 2 v 3 M 12 17 A 5 5 0 1 0 22 17 A 5 5 0 1 0 12 17 Z",
        ["Table"] = "M 12 3 v 18 M 5 3 H 19 A 2 2 0 0 1 21 5 V 19 A 2 2 0 0 1 19 21 H 5 A 2 2 0 0 1 3 19 V 5 A 2 2 0 0 1 5 3 Z M 3 9 h 18 M 3 15 h 18",
        ["Settings"] = "M 9.671 4.136 a 2.34 2.34 0 0 1 4.659 0 2.34 2.34 0 0 0 3.319 1.915 2.34 2.34 0 0 1 2.33 4.033 2.34 2.34 0 0 0 0 3.831 2.34 2.34 0 0 1 -2.33 4.033 2.34 2.34 0 0 0 -3.319 1.915 2.34 2.34 0 0 1 -4.659 0 2.34 2.34 0 0 0 -3.32 -1.915 2.34 2.34 0 0 1 -2.33 -4.033 2.34 2.34 0 0 0 0 -3.831 A 2.34 2.34 0 0 1 6.35 6.051 a 2.34 2.34 0 0 0 3.319 -1.915 M 9 12 A 3 3 0 1 0 15 12 A 3 3 0 1 0 9 12 Z",
        ["Sun"] = "M 8 12 A 4 4 0 1 0 16 12 A 4 4 0 1 0 8 12 Z M 12 2 v 2 M 12 20 v 2 M 4.93 4.93 l 1.41 1.41 M 17.66 17.66 l 1.41 1.41 M 2 12 h 2 M 20 12 h 2 M 6.34 17.66 l -1.41 1.41 M 19.07 4.93 l -1.41 1.41",
        ["Moon"] = "M 20.985 12.486 a 9 9 0 1 1 -9.473 -9.472 c .405 -.022 .617 .46 .402 .803 a 6 6 0 0 0 8.268 8.268 c .344 -.215 .825 -.004 .803 .401",
        ["ZoomIn"] = "M 3 11 A 8 8 0 1 0 19 11 A 8 8 0 1 0 3 11 Z M 21 21 L 16.65 16.65 M 11 8 L 11 14 M 8 11 L 14 11",
        ["ZoomOut"] = "M 3 11 A 8 8 0 1 0 19 11 A 8 8 0 1 0 3 11 Z M 21 21 L 16.65 16.65 M 8 11 L 14 11",
        ["Zoom100"] = "M 8 11 l 2 2 4 -4 M 3 11 A 8 8 0 1 0 19 11 A 8 8 0 1 0 3 11 Z M 21 21 l -4.3 -4.3",
        ["PageWidth"] = "M 18 8 l 4 4 -4 4 M 2 12 h 20 M 6 8 l -4 4 4 4",
        ["Sidebar"] = "M 5 3 H 19 A 2 2 0 0 1 21 5 V 19 A 2 2 0 0 1 19 21 H 5 A 2 2 0 0 1 3 19 V 5 A 2 2 0 0 1 5 3 Z M 9 3 v 18",
        ["Close"] = "M 18 6 6 18 M 6 6 l 12 12",
        ["Plus"] = "M 5 12 h 14 M 12 5 v 14",
        ["ChevronDown"] = "M 6 9 l 6 6 6 -6",
        ["ChevronRight"] = "M 9 18 l 6 -6 -6 -6",
        ["More"] = "M 11 12 A 1 1 0 1 0 13 12 A 1 1 0 1 0 11 12 Z M 18 12 A 1 1 0 1 0 20 12 A 1 1 0 1 0 18 12 Z M 4 12 A 1 1 0 1 0 6 12 A 1 1 0 1 0 4 12 Z",
        ["Document"] = "M 6 22 a 2 2 0 0 1 -2 -2 V 4 a 2 2 0 0 1 2 -2 h 8 a 2.4 2.4 0 0 1 1.704 .706 l 3.588 3.588 A 2.4 2.4 0 0 1 20 8 v 12 a 2 2 0 0 1 -2 2 z M 14 2 v 5 a 1 1 0 0 0 1 1 h 5 M 10 9 H 8 M 16 13 H 8 M 16 17 H 8",
        ["Markdown"] = "M 6 22 a 2 2 0 0 1 -2 -2 V 4 a 2 2 0 0 1 2 -2 h 8 a 2.4 2.4 0 0 1 1.704 .706 l 3.588 3.588 A 2.4 2.4 0 0 1 20 8 v 12 a 2 2 0 0 1 -2 2 z M 14 2 v 5 a 1 1 0 0 0 1 1 h 5 M 10 12.5 8 15 l 2 2.5 M 14 12.5 l 2 2.5 -2 2.5",
        ["TextFile"] = "M 6 22 a 2 2 0 0 1 -2 -2 V 4 a 2 2 0 0 1 2 -2 h 8 a 2.4 2.4 0 0 1 1.704 .706 l 3.588 3.588 A 2.4 2.4 0 0 1 20 8 v 12 a 2 2 0 0 1 -2 2 z M 14 2 v 5 a 1 1 0 0 0 1 1 h 5",
        ["Recent"] = "M 2 12 A 10 10 0 1 0 22 12 A 10 10 0 1 0 2 12 Z M 12 6 v 6 l 4 2",
        ["ParagraphMarks"] = "M 13 4 v 16 M 17 4 v 16 M 19 4 H 9.5 a 4.5 4.5 0 0 0 0 9 H 13",
        ["Ruler"] = "M 21.3 15.3 a 2.4 2.4 0 0 1 0 3.4 l -2.6 2.6 a 2.4 2.4 0 0 1 -3.4 0 L 2.7 8.7 a 2.41 2.41 0 0 1 0 -3.4 l 2.6 -2.6 a 2.41 2.41 0 0 1 3.4 0 Z M 14.5 12.5 l 2 -2 M 11.5 9.5 l 2 -2 M 8.5 6.5 l 2 -2 M 17.5 15.5 l 2 -2",
        ["Indent"] = "M 21 5 H 11 M 21 12 H 11 M 21 19 H 11 M 3 8 l 4 4 -4 4",
        ["Outdent"] = "M 21 5 H 11 M 21 12 H 11 M 21 19 H 11 M 7 8 l -4 4 4 4",
        ["Check"] = "M 20 6 9 17 l -5 -5",
        ["Info"] = "M 2 12 A 10 10 0 1 0 22 12 A 10 10 0 1 0 2 12 Z M 12 16 v -4 M 12 8 h .01",
        ["Warning"] = "M 21.73 18 l -8 -14 a 2 2 0 0 0 -3.48 0 l -8 14 A 2 2 0 0 0 4 21 h 16 a 2 2 0 0 0 1.73 -3 M 12 9 v 4 M 12 17 h .01",
        ["Help"] = "M 12 5 v 16 M 20.001 19 A 2 2 0 0 0 22 17 V 5 a 2 2 0 0 0 -1.999 -2 L 16 3.002 A 5 5 0 0 0 12 5 a 5 5 0 0 0 -4 -2 H 4 a 2 2 0 0 0 -2 2 v 12 a 2 2 0 0 0 1.999 2 H 8 a 5 5 0 0 1 4 2 5 5 0 0 1 4 -2 z",
        ["Heading"] = "M 4 12 h 8 M 4 18 V 6 M 12 18 V 6 M 17 12 l 3 -2 v 8",
        ["Wrap"] = "M 16 16 l -3 3 3 3 M 3 12 h 14.5 a 1 1 0 0 1 0 7 H 13 M 3 19 h 6 M 3 5 h 18",
        ["StatusBar"] = "M 5 3 H 19 A 2 2 0 0 1 21 5 V 19 A 2 2 0 0 1 19 21 H 5 A 2 2 0 0 1 3 19 V 5 A 2 2 0 0 1 5 3 Z M 3 15 h 18",
        ["Menu"] = "M 4 5 h 16 M 4 12 h 16 M 4 19 h 16",
        ["LineSpacing"] = "M 12 2 v 20 M 8 18 l 4 4 4 -4 M 8 6 l 4 -4 4 4",
        ["Update"] = "M 3 12 a 9 9 0 0 1 9 -9 9.75 9.75 0 0 1 6.74 2.74 L 21 8 M 21 3 v 5 h -5 M 21 12 a 9 9 0 0 1 -9 9 9.75 9.75 0 0 1 -6.74 -2.74 L 3 16 M 8 16 H 3 v 5",
        ["Export"] = "M 6 22 a 2 2 0 0 1 -2 -2 V 4 a 2 2 0 0 1 2 -2 h 8 a 2.4 2.4 0 0 1 1.704 .706 l 3.588 3.588 A 2.4 2.4 0 0 1 20 8 v 12 a 2 2 0 0 1 -2 2 z M 14 2 v 5 a 1 1 0 0 0 1 1 h 5 M 12 18 v -6 M 9 15 l 3 3 3 -3",
        ["SelectAll"] = "M 17 22 h -1 a 4 4 0 0 1 -4 -4 V 6 a 4 4 0 0 1 4 -4 h 1 M 7 22 h 1 a 4 4 0 0 0 4 -4 M 7 2 h 1 a 4 4 0 0 1 4 4",
        ["Classic"] = "M 4 4 H 20 A 2 2 0 0 1 22 6 V 18 A 2 2 0 0 1 20 20 H 4 A 2 2 0 0 1 2 18 V 6 A 2 2 0 0 1 4 4 Z M 14 4 v 4 M 18 4 v 4 M 2 8 h 20",
        ["Hawkline"] = "M 5 3 H 19 A 2 2 0 0 1 21 5 V 19 A 2 2 0 0 1 19 21 H 5 A 2 2 0 0 1 3 19 V 5 A 2 2 0 0 1 5 3 Z M 3 9 h 18 M 9 21 V 9",
        ["Folder"] = "M20 20a2 2 0 0 0 2-2V8a2 2 0 0 0-2-2h-7.9a2 2 0 0 1-1.69-.9L9.6 3.9A2 2 0 0 0 7.93 3H4a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2Z",
        ["FolderPlus"] = "M12 10v6 M9 13h6 M20 20a2 2 0 0 0 2-2V8a2 2 0 0 0-2-2h-7.9a2 2 0 0 1-1.69-.9L9.6 3.9A2 2 0 0 0 7.93 3H4a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2Z",
        ["File"] = "M15 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7Z M14 2v4a2 2 0 0 0 2 2h4",
        ["FileText"] = "M15 2H6a2 2 0 0 0-2 2v16a2 2 0 0 0 2 2h12a2 2 0 0 0 2-2V7Z M14 2v4a2 2 0 0 0 2 2h4 M10 9H8 M16 13H8 M16 17H8",
        ["Server"] = "M4 2h16a2 2 0 0 1 2 2v4a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2V4a2 2 0 0 1 2-2Z M4 14h16a2 2 0 0 1 2 2v4a2 2 0 0 1-2 2H4a2 2 0 0 1-2-2v-4a2 2 0 0 1 2-2Z M6 6h.01 M6 18h.01",
        ["Upload"] = "M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4 M17 8l-5-5-5 5 M12 3v12",
        ["Download"] = "M21 15v4a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-4 M7 10l5 5 5-5 M12 15V3",
        ["Refresh"] = "M3 12a9 9 0 0 1 9-9 9.75 9.75 0 0 1 6.74 2.74L21 8 M21 3v5h-5 M21 12a9 9 0 0 1-9 9 9.75 9.75 0 0 1-6.74-2.74L3 16 M8 16H3v5",
        ["ArrowUp"] = "M5 12l7-7 7 7 M12 19V5",
        ["ParentDir"] = "M14 9 9 4 4 9 M20 20h-7a4 4 0 0 1-4-4V4",
        ["Home"] = "M15 21v-8a1 1 0 0 0-1-1h-4a1 1 0 0 0-1 1v8 M3 10a2 2 0 0 1 .709-1.528l7-5.999a2 2 0 0 1 2.582 0l7 5.999A2 2 0 0 1 21 10v9a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2z",
        ["Transfer"] = "M8 3 4 7l4 4 M4 7h16 M16 21l4-4-4-4 M20 17H4",
        ["List"] = "M3 12h.01 M3 18h.01 M3 6h.01 M8 12h13 M8 18h13 M8 6h13",
        ["Lock"] = "M5 11h14a2 2 0 0 1 2 2v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-7a2 2 0 0 1 2-2Z M7 11V7a5 5 0 0 1 10 0v4",
        ["Unlock"] = "M5 11h14a2 2 0 0 1 2 2v7a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2v-7a2 2 0 0 1 2-2Z M7 11V7a5 5 0 0 1 9.9-1",
        ["Plug"] = "M12 22v-5 M9 8V2 M15 8V2 M18 8v5a4 4 0 0 1-4 4h-4a4 4 0 0 1-4-4V8Z",
        ["Unplug"] = "M19 5l3-3 M2 22l3-3 M6.3 20.3a2.4 2.4 0 0 0 3.4 0L12 18l-6-6-2.3 2.3a2.4 2.4 0 0 0 0 3.4Z M7.5 13.5 10 11 M10.5 16.5 13 14 M12 6l6 6 2.3-2.3a2.4 2.4 0 0 0 0-3.4l-2.6-2.6a2.4 2.4 0 0 0-3.4 0Z",
        ["Trash"] = "M3 6h18 M19 6v14c0 1-1 2-2 2H7c-1 0-2-1-2-2V6 M8 6V4c0-1 1-2 2-2h4c1 0 2 1 2 2v2 M10 11v6 M14 11v6",
        ["Rename"] = "M21.174 6.812a1 1 0 0 0-3.986-3.987L3.842 16.174a2 2 0 0 0-.5.83l-1.321 4.352a.5.5 0 0 0 .623.622l4.353-1.32a2 2 0 0 0 .83-.497z M15 5l4 4",
        ["Pause"] = "M15 4h2a1 1 0 0 1 1 1v14a1 1 0 0 1-1 1h-2a1 1 0 0 1-1-1V5a1 1 0 0 1 1-1Z M7 4h2a1 1 0 0 1 1 1v14a1 1 0 0 1-1 1H7a1 1 0 0 1-1-1V5a1 1 0 0 1 1-1Z",
        ["Play"] = "M6 3 20 12 6 21Z",
        ["Retry"] = "M3 12a9 9 0 1 0 9-9 9.75 9.75 0 0 0-6.74 2.74L3 8 M3 3v5h5",
        ["Eye"] = "M2.062 12.348a1 1 0 0 1 0-.696 10.75 10.75 0 0 1 19.876 0 1 1 0 0 1 0 .696 10.75 10.75 0 0 1-19.876 0 M9 12a3 3 0 1 0 6 0 3 3 0 1 0-6 0",
        ["Key"] = "M2.586 17.414A2 2 0 0 0 2 18.828V21a1 1 0 0 0 1 1h3a1 1 0 0 0 1-1v-1a1 1 0 0 1 1-1h1a1 1 0 0 0 1-1v-1a1 1 0 0 1 1-1h.172a2 2 0 0 0 1.414-.586l.814-.814a6.5 6.5 0 1 0-4-4z M16 7.5a.5.5 0 1 0 1 0 .5.5 0 1 0-1 0",
        ["Globe"] = "M2 12a10 10 0 1 0 20 0 10 10 0 1 0-20 0 M12 2a14.5 14.5 0 0 0 0 20 14.5 14.5 0 0 0 0-20 M2 12h20",
        ["Bookmark"] = "M19 21l-7-4-7 4V5a2 2 0 0 1 2-2h10a2 2 0 0 1 2 2v16z",
        ["Terminal"] = "M4 17l6-6-6-6 M12 19h8",
        ["HardDrive"] = "M22 12H2 M5.45 5.11 2 12v6a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2v-6l-3.45-6.89A2 2 0 0 0 16.76 4H7.24a2 2 0 0 0-1.79 1.11z M6 16h.01 M10 16h.01",
        ["Shield"] = "M20 13c0 5-3.5 7.5-7.66 8.95a1 1 0 0 1-.67-.01C7.5 20.5 4 18 4 13V6a1 1 0 0 1 1-1c2 0 4.5-1.2 6.24-2.72a1.17 1.17 0 0 1 1.52 0C14.51 3.81 17 5 19 5a1 1 0 0 1 1 1z M9 12l2 2 4-4",
        ["External"] = "M15 3h6v6 M10 14 21 3 M18 13v6a2 2 0 0 1-2 2H5a2 2 0 0 1-2-2V8a2 2 0 0 1 2-2h6",
        ["Sync"] = "M21 16l-4 4-4-4 M17 20V4 M3 8l4-4 4 4 M7 4v16",
        ["Search"] = "M21 21l-4.34-4.34 M3 11a8 8 0 1 0 16 0 8 8 0 1 0-16 0",
        ["Activity"] = "M22 12h-2.48a2 2 0 0 0-1.93 1.46l-2.35 8.36a.25.25 0 0 1-.48 0L9.24 2.18a.25.25 0 0 0-.48 0l-2.35 8.36A2 2 0 0 1 4.49 12H2",
        ["Zap"] = "M4 14a1 1 0 0 1-.78-1.63l9.9-10.2a.5.5 0 0 1 .86.46l-1.92 6.02A1 1 0 0 0 13 10h7a1 1 0 0 1 .78 1.63l-9.9 10.2a.5.5 0 0 1-.86-.46l1.92-6.02A1 1 0 0 0 11 14z",
    };
}
