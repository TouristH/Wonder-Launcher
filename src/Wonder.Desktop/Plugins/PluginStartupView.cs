// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.Extensibility;

namespace Wonder.Desktop;

internal sealed class PluginStartupView : Border
{
    private readonly StackPanel _lines = new() { Spacing = 0, VerticalAlignment = VerticalAlignment.Center };
    private readonly List<TextBlock> _blocks = [];

    public PluginStartupView()
    {
        Name = "PluginStartup";
        Background = Brush.Parse("#14161A");
        Padding = new Thickness(40);
        Child = new ScrollViewer { Content = _lines };
        AutomationProperties.SetName(this, "Wonder 启动信息");
    }

    public void ShowLines(IReadOnlyList<PluginStartupPlayback.Line> lines)
    {
        while (_blocks.Count < lines.Count)
        {
            var block = new TextBlock
            {
                FontFamily = PageStyles.MonoFamily, FontSize = 13, LineHeight = 20,
                TextWrapping = TextWrapping.Wrap
            };
            _blocks.Add(block);
            _lines.Children.Add(block);
        }
        for (var index = 0; index < _blocks.Count; index++)
        {
            var block = _blocks[index];
            block.IsVisible = index < lines.Count;
            if (!block.IsVisible) continue;
            var line = lines[index];
            block.Text = line.Text + (line.CursorVisible ? "▌" : "");
            block.Foreground = Brush.Parse(line.Color ?? "#E8EAED");
        }
    }
}
