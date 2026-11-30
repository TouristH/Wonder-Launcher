// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.Workspace;
using Wonder.Desktop.Components;
using Wonder.Extensibility.Contracts;

namespace Wonder.Desktop;

internal sealed class AreaView : Border, IDisposable
{
    public const double HeaderHeight = 46;
    public const double Inset = 14;
    public Area Area { get; }
    public Dictionary<string, ComponentView> Components { get; } = new();
    private readonly Canvas _canvas;
    internal PluginBoardRegistration? BoardRegistration { get; }
    internal PluginBoardView? BoardView { get; }
    private readonly TextBlock _title;
    private readonly TextBlock _hint;
    private readonly TextBlock _number;
    private readonly WorkspaceCenterOverlay _centerOverlay;
    private readonly WorkspaceGridOverlay _gridOverlay;
    private readonly ComponentHost _host;
    private double _scale = 1;

    public AreaView(Area area, int index, ComponentHost host, bool showNumber = false, PluginBoardRegistration? board = null)
    {
        Area = area;
        _host = host;
        Background = WonderMaterials.FrostedPanel;
        BorderBrush = WonderMaterials.GlassRim;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(16);
        ClipToBounds = true;
        var grid = new Grid { RowDefinitions = new RowDefinitions("46,*") };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto"), Margin = new Thickness(17, 0, 17, 0), Background = Brushes.Transparent };
        _number = new TextBlock { FontFamily = new FontFamily("Cascadia Mono,Consolas,monospace"), Foreground = Palette.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), IsVisible = showNumber };
        _title = new TextBlock { FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Palette.Text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0) };
        _hint = new TextBlock { Text = "⠿", FontSize = 18, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(_title, 1);
        Grid.SetColumn(_hint, 2);
        header.Children.Add(_number);
        header.Children.Add(_title);
        header.Children.Add(_hint);
        ToolTip.SetTip(header, "长按顶边栏拖动：目标边缘上下左右摆放，中央交换位置");
        _canvas = new Canvas { ClipToBounds = true, Margin = new Thickness(Inset, 0, Inset, Inset) };
        Grid.SetRow(_canvas, 1);
        grid.Children.Add(header);
        BoardRegistration = board;
        if (board is not null)
        {
            BoardView = new PluginBoardView(board) { Focusable = true };
            Grid.SetRow(BoardView, 1);
            grid.Children.Add(BoardView);
        }
        _gridOverlay = new WorkspaceGridOverlay { IsVisible = false, IsHitTestVisible = false, Opacity = .55, Margin = new Thickness(Inset, 0, Inset, Inset) };
        Grid.SetRow(_gridOverlay, 1);
        grid.Children.Add(_gridOverlay);
        grid.Children.Add(_canvas);
        _centerOverlay = new WorkspaceCenterOverlay(area) { IsVisible = false, IsHitTestVisible = false };
        Grid.SetRow(_centerOverlay, 1);
        grid.Children.Add(_centerOverlay);
        Child = grid;
        RefreshContents(index);
    }

    internal void RefreshContents(int index)
    {
        _number.Text = (index + 1).ToString("00");
        _title.Text = Area.Title;
        ToolTip.SetTip(_title, Area.Title + "\n右键可重命名功能区");
        foreach (var old in Components.Values) old.Dispose();
        Components.Clear();
        _canvas.Children.Clear();
        foreach (var component in Area.Components)
        {
            var view = new ComponentView(component, _host);
            view.SetAreaPresentation(Area.SidebarEdge != SidebarEdge.None, double.NaN);
            Components.Add(component.Id, view);
            _canvas.Children.Add(view);
        }
        if (Area.Components.Count == 0 && BoardView is null)
        {
            var placeholder = new TextBlock { Text = "右键打开组件库，或拖入组件", FontSize = 12, Foreground = Palette.Muted, IsHitTestVisible = false };
            Canvas.SetLeft(placeholder, 10);
            Canvas.SetTop(placeholder, 12);
            _canvas.Children.Add(placeholder);
        }
    }

    public void ShowNumber(bool visible) => _number.IsVisible = visible;

    public void ShowCenter(bool visible) => _centerOverlay.IsVisible = visible;

    public void ShowGrid(bool visible) => _gridOverlay.IsVisible = visible;

    public void SetScale(double scale)
    {
        _scale = scale;
        _gridOverlay.Unit = Wonder.Extensibility.Contracts.ComponentGrid.Unit * scale;
        _gridOverlay.InvalidateVisual();
        foreach (var component in Components.Values) component.SetScale(scale);
    }

    public void SetRuntimeVisible(bool visible)
    {
        foreach (var view in Components.Values) view.SetRuntimeVisible(visible);
    }

    public void Dispose()
    {
        BoardView?.Dispose();
        foreach (var view in Components.Values) view.Dispose();
    }

    public void Highlight(bool source, bool target, bool pending = false, AreaPlacement? placement = null)
    {
        BorderBrush = source || target || pending ? WonderMaterials.ActiveGlassRim : WonderMaterials.GlassRim;
        Background = target && placement is null ? Palette.Active : WonderMaterials.FrostedPanel;
        Opacity = source ? .65 : 1;
        _hint.Text = target ? placement switch
        {
            AreaPlacement.Top => "放在上方", AreaPlacement.Bottom => "放在下方",
            AreaPlacement.Left => "放在左侧", AreaPlacement.Right => "放在右侧", _ => "松开交换"
        } : source ? "拖动中" : pending ? "按住…" : "⠿";
        _hint.FontSize = source || target || pending ? 11 : 18;
    }

    public Rect ComponentRect(ComponentView view, Size areaSize)
    {
        view.SetAreaPresentation(Area.SidebarEdge != SidebarEdge.None, areaSize.Width);
        var desktop = _host.GetDefinition(view.Item).Desktop;
        return ComponentRect(areaSize, view.Footprint, view.Item.X + Area.CenterX, view.Item.Y + Area.CenterY,
            view.IsSidebarButton ? Inset + 1 : desktop.StretchToAreaWidth ? desktop.HorizontalMargin : null);
    }

    internal static Rect ComponentRect(Size areaSize, Size size, double offsetX, double offsetY, double? horizontalMargin)
    {
        var position = WorkspaceLayout.FromCenterOffset(areaSize.Width, areaSize.Height, size.Width, size.Height, offsetX, offsetY);
        if (horizontalMargin is { } margin)
        {
            position.X = Math.Clamp(position.X, margin, Math.Max(margin, areaSize.Width - margin - size.Width));
            position.Y = Math.Clamp(position.Y, HeaderHeight + 1, Math.Max(HeaderHeight + 1, areaSize.Height - Inset - 1 - size.Height));
        }
        return new Rect(position.X, position.Y, size.Width, size.Height);
    }

    public Size GetComponentFootprint(ComponentItem item) => ComponentView.GetFootprint(
        _host.GetDefinition(item), Bounds.Width, _scale,
        Area.SidebarEdge != SidebarEdge.None && _host.Registry.Find(item.DefinitionId)?.SidebarEntry is not null);

    public void PositionComponents(Size size)
    {
        _gridOverlay.Origin = new Point(size.Width / 2 + Area.CenterX - Inset - 1, size.Height / 2 + Area.CenterY - HeaderHeight - 1);
        _gridOverlay.InvalidateVisual();
        _centerOverlay.Origin = new Point(size.Width / 2 + Area.CenterX - 1, size.Height / 2 + Area.CenterY - HeaderHeight - 1);
        _centerOverlay.InvalidateVisual();
        foreach (var view in Components.Values)
        {
            var rect = ComponentRect(view, size);
            view.Width = rect.Width;
            view.Height = rect.Height;
            Canvas.SetLeft(view, rect.X - Inset - 1);
            Canvas.SetTop(view, rect.Y - HeaderHeight - 1);
        }
    }
}
