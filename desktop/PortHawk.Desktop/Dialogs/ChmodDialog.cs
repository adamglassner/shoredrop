using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace PortHawk.Desktop.Dialogs;

/// <summary>Change permissions: a grid of read/write/run checkboxes kept in step with the number (755).</summary>
public static class ChmodDialog
{
    public static async Task<int?> Show(Window owner, string what, int mode)
    {
        if (MessageDialog.AutoAnswer != null) return MessageDialog.AutoAnswer("chmod " + what) == 0 ? mode : null;
        var boxes = new CheckBox[9];
        var number = new TextBox { Width = 80, Text = Convert.ToString(mode & 0x1FF, 8).PadLeft(3, '0'), FontFamily = new FontFamily("Menlo, DejaVu Sans Mono, Consolas, monospace") };
        bool updating = false;
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("90,80,80,80"), RowDefinitions = new RowDefinitions("Auto,Auto,Auto,Auto"), Margin = new Thickness(0, 6, 0, 0) };
        string[] who = { "Owner", "Group", "Everyone" }, what3 = { "Read", "Write", "Run" };
        for (int c = 0; c < 3; c++)
        {
            var h = new TextBlock { Text = what3[c], FontWeight = FontWeight.SemiBold, FontSize = 12 };
            Grid.SetColumn(h, c + 1);
            grid.Children.Add(h);
        }
        for (int r = 0; r < 3; r++)
        {
            var l = new TextBlock { Text = who[r], VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(l, r + 1);
            grid.Children.Add(l);
            for (int c = 0; c < 3; c++)
            {
                int bit = 8 - (r * 3 + c);
                var cb = new CheckBox { IsChecked = (mode & (1 << bit)) != 0 };
                boxes[r * 3 + c] = cb;
                cb.IsCheckedChanged += (_, _) =>
                {
                    if (updating) return;
                    updating = true;
                    number.Text = Convert.ToString(Value(), 8).PadLeft(3, '0');
                    updating = false;
                };
                Grid.SetRow(cb, r + 1);
                Grid.SetColumn(cb, c + 1);
                grid.Children.Add(cb);
            }
        }
        int Value()
        {
            int v = 0;
            for (int i = 0; i < 9; i++) if (boxes[i].IsChecked == true) v |= 1 << (8 - i);
            return v;
        }
        number.TextChanged += (_, _) =>
        {
            if (updating) return;
            try
            {
                int v = Convert.ToInt32(number.Text ?? "0", 8);
                if (v is < 0 or > 0x1FF) return;
                updating = true;
                for (int i = 0; i < 9; i++) boxes[i].IsChecked = (v & (1 << (8 - i))) != 0;
                updating = false;
            }
            catch { }
        };
        var panel = new StackPanel { Spacing = 10, Children = { grid, new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { new TextBlock { Text = "Number", VerticalAlignment = VerticalAlignment.Center }, number } } } };
        int r2 = await MessageDialog.AskWith(owner, "Change permissions", $"Who may read, change and run {what}.", panel, new[] { "Apply", "Cancel" }, 0, 1);
        return r2 == 0 ? Value() : null;
    }
}
