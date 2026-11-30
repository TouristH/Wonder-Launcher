// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Wonder.Desktop.Components;

internal static class PluginDocumentFolder
{
    public static Button CreateButton(string title) => new()
    {
        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
        Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(12),
        Content = new StackPanel
        {
            Spacing = 8, Children = { Icon(96), new TextBlock { Text = title, HorizontalAlignment = HorizontalAlignment.Center } }
        }
    };

    public static Control Header(string title) => new StackPanel
    {
        Orientation = Orientation.Horizontal, Spacing = 8,
        Children = { Icon(26), new TextBlock { Text = title, VerticalAlignment = VerticalAlignment.Center } }
    };

    private static Viewbox Icon(double width)
    {
        var layers = new Canvas { Width = 72, Height = 54, IsHitTestVisible = false };
        Add("M4,11 Q4,7 8,7 L27,7 L33,13 L64,13 Q68,13 68,17 L68,46 L4,46 Z", "#A97137");
        Add("M10,18 L60,15 L62,41 L11,43 Z", "#EBDEC0");
        Add("M3,23 Q3,20 7,20 L67,20 Q71,20 70,24 L66,46 Q65,49 61,49 L11,49 Q7,49 6,45 Z", "#D9A558");
        Add("M15,27 L39,27 L38,31 L14,31 Z", "#F8E5BE");
        return new Viewbox { Width = width, Height = width * .75, Child = layers };

        void Add(string shape, string fill) => layers.Children.Add(new Avalonia.Controls.Shapes.Path
        { Data = StreamGeometry.Parse(shape), Fill = Brush.Parse(fill) });
    }
}
