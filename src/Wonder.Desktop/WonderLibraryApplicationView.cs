// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.Desktop.Components;
using Wonder.Extensibility.Contracts;

namespace Wonder.Desktop;

/// <summary>Library-only presentation of one application, including its workspace presence and live operations.</summary>
internal sealed class WonderLibraryApplicationView : Border
{
    private readonly StatusTextBlock _placement = new();
    private int _shortcutCount = -1;
    internal Border DragHandle { get; }
    internal ComponentView Operations { get; }
    internal ComponentRegistration? Registration { get; }

    public WonderLibraryApplicationView(ComponentDefinition definition, ComponentRegistration? registration, ComponentView operations, bool expanded, Action<bool> expansionChanged)
    {
        Registration = registration;
        Operations = operations;
        Width = 292;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(0, 0, 16, 16);
        CornerRadius = PageStyles.CardRadius;
        this.Bind(BackgroundProperty, this.GetResourceObservable(WonderSurfaceMaterials.CardKey));
        this.Bind(BorderBrushProperty, this.GetResourceObservable(WonderSurfaceMaterials.RimKey));
        BorderThickness = new Thickness(1);
        Padding = new Thickness(16);
        AutomationProperties.SetName(this, definition.Title + " · 库内应用");

        var heading = new StackPanel { Spacing = 2 };
        heading.Children.Add(PageStyles.SectionTitle(definition.Title));
        heading.Children.Add(_placement);
        DragHandle = new Border
        {
            Background = Brushes.Transparent, Child = heading,
            Padding = new Thickness(4, 2, 4, 2), Cursor = new Cursor(StandardCursorType.Hand)
        };
        AutomationProperties.SetName(DragHandle, "拖动" + definition.Title);
        ToolTip.SetTip(DragHandle, "拖到功能区创建快捷方式");

        var toggle = new ToggleButton { IsChecked = expanded, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(toggle, 1);
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), ColumnSpacing = 6 };
        header.Children.Add(DragHandle);
        header.Children.Add(toggle);
        var layout = new StackPanel { Spacing = 8 };
        layout.Children.Add(header);
        layout.Children.Add(PageStyles.Hint(definition.Description));
        layout.Children.Add(Operations);
        Child = layout;

        void ShowOperations(bool show)
        {
            Operations.IsVisible = show;
            toggle.Content = show ? "收起" : "展开";
            AutomationProperties.SetName(toggle, (show ? "收起" : "展开") + definition.Title + "的操作");
        }
        ShowOperations(expanded);
        toggle.IsCheckedChanged += (_, _) =>
        {
            var show = toggle.IsChecked == true;
            ShowOperations(show);
            expansionChanged(show);
        };
    }

    public void SetShortcutCount(int count)
    {
        if (_shortcutCount == count) return;
        _shortcutCount = count;
        _placement.Text = count == 0 ? "仅在组件库" : $"工作区有 {count} 个快捷方式";
        _placement.Tone = count == 0 ? TextTone.Muted : TextTone.Accent;
    }
}
