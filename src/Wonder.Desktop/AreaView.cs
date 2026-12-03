// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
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
    internal PluginBoardRegistration? BoardRegistration { get; private set; }
    internal PluginBoardView? BoardView { get; private set; }
    private TextBlock? _placeholder;
    private readonly TextBlock _title;
    private readonly TextBlock _hint;
    private readonly TextBlock _number;
    private readonly WorkspaceCenterOverlay _centerOverlay;
    private readonly WorkspaceGridOverlay _gridOverlay;
    private readonly ComponentHost _host;
    private readonly Button _panelSwitch = new() { IsVisible = false, VerticalAlignment = VerticalAlignment.Center };
    private ComponentItem[] _panels = [];
    private string? _activePanelId;
    private double _scale = 1;

    public AreaView(Area area, int index, ComponentHost host, bool showNumber = false)
    {
        Area = area;
        _host = host;
        Background = WonderMaterials.FrostedPanel;
        BorderBrush = WonderMaterials.GlassRim;
        BorderThickness = new Thickness(1);
        CornerRadius = new CornerRadius(16);
        ClipToBounds = true;
        var grid = new Grid { RowDefinitions = new RowDefinitions("46,*") };
        var header = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), Margin = new Thickness(17, 0, 17, 0), Background = Brushes.Transparent };
        _number = new TextBlock { FontFamily = new FontFamily("Cascadia Mono,Consolas,monospace"), Foreground = Palette.Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 12, 0), IsVisible = showNumber };
        _title = new TextBlock { FontSize = 14, FontWeight = FontWeight.SemiBold, Foreground = Palette.Text, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(0, 0, 10, 0) };
        _hint = new TextBlock { Text = "⠿", FontSize = 18, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(_title, 1);
        Grid.SetColumn(_panelSwitch, 2);
        Grid.SetColumn(_hint, 3);
        AutomationProperties.SetName(_panelSwitch, "切换功能区面板");
        _panelSwitch.Click += (_, _) =>
        {
            var next = (ActivePanelIndex + 1) % Math.Max(1, PanelCount);
            _activePanelId = BoardView is not null && next == 0 ? null : _panels[next - BoardSlots].Id;
            (Parent as WorkspaceView)?.InvalidateArrange();
        };
        header.Children.Add(_number);
        header.Children.Add(_title);
        header.Children.Add(_panelSwitch);
        header.Children.Add(_hint);
        ToolTip.SetTip(header, "长按顶边栏拖动：目标边缘上下左右摆放，中央交换位置");
        _canvas = new Canvas { ClipToBounds = true, Margin = new Thickness(Inset, 0, Inset, Inset) };
        Grid.SetRow(_canvas, 1);
        grid.Children.Add(header);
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

    internal void SetBoard(PluginBoardRegistration? registration, Action dismiss)
    {
        if (ReferenceEquals(registration, BoardRegistration)) return;
        var grid = (Grid)Child!;
        if (BoardView is { } previous)
        {
            previous.Dispose();
            grid.Children.Remove(previous);
            BoardView = null;
        }
        BoardRegistration = registration;
        if (registration is null) return;
        var board = new PluginBoardView(registration) { Focusable = true };
        BoardView = board;
        Grid.SetRow(board, 1);
        grid.Children.Insert(grid.Children.IndexOf(_gridOverlay), board);
        board.Dismissed += dismiss;
        board.Open();
    }

    internal void RefreshContents(int index, IReadOnlySet<string>? changedDefinitions = null)
    {
        RefreshPanelSlots();
        _number.Text = (index + 1).ToString("00");
        if (_title.Text != Area.Title)
        {
            _title.Text = Area.Title;
            ToolTip.SetTip(_title, Area.Title + "\n右键可重命名功能区");
        }
        var current = Area.Components.ToHashSet();
        foreach (var view in Components.Values.ToArray())
        {
            if (current.Contains(view.Item) && view.BoundApplication == view.Item.Application &&
                changedDefinitions?.Contains(view.Item.DefinitionId) != true) continue;
            Components.Remove(view.Item.Id);
            view.Dispose();
            _canvas.Children.Remove(view);
        }
        var empty = Area.Components.Count == 0 && BoardView is null;
        if (empty && _placeholder is null)
        {
            _placeholder = new TextBlock { Text = "右键打开组件库，或拖入组件", FontSize = 12, Foreground = Palette.Muted, IsHitTestVisible = false };
            Canvas.SetLeft(_placeholder, 10);
            Canvas.SetTop(_placeholder, 12);
            _canvas.Children.Add(_placeholder);
        }
        else if (!empty && _placeholder is not null)
        {
            _canvas.Children.Remove(_placeholder);
            _placeholder = null;
        }
        for (var i = 0; i < Area.Components.Count; i++)
        {
            var item = Area.Components[i];
            if (!Components.TryGetValue(item.Id, out var view))
            {
                view = new ComponentView(item, _host);
                view.SetScale(_scale);
                view.SetAreaPresentation(Area.SidebarEdge != SidebarEdge.None, Bounds.Width > 0 ? Bounds.Width : double.NaN);
                Components.Add(item.Id, view);
                _canvas.Children.Insert(i, view);
            }
            else if (_canvas.Children[i] != view)
                _canvas.Children.Move(_canvas.Children.IndexOf(view), i);
        }
    }

    public void ShowNumber(bool visible) => _number.IsVisible = visible;

    internal IEnumerable<ComponentView> ComponentsInHitOrder() =>
        _canvas.Children.OfType<ComponentView>().Reverse().OrderByDescending(view => view.ZIndex);

    public void ShowCenter(bool visible) => _centerOverlay.IsVisible = visible;

    public void ShowGrid(bool visible) => _gridOverlay.IsVisible = visible;

    private int BoardSlots => BoardView is null ? 0 : 1;
    private int PanelCount => _panels.Length + BoardSlots;
    private int ActivePanelIndex => _activePanelId is null ? 0 :
        Math.Max(0, Array.FindIndex(_panels, item => item.Id == _activePanelId) + BoardSlots);

    internal void RefreshPanelSlots()
    {
        _panels = Area.Components.Where(item => item.LayoutMode == ComponentLayoutMode.Fill).ToArray();
        if (!_panels.Any(item => item.Id == _activePanelId)) _activePanelId = null;
    }

    internal void SelectPanel(ComponentItem? item)
    {
        _activePanelId = item?.Id;
        (Parent as WorkspaceView)?.InvalidateArrange();
    }

    private static WonderPanelLayout PanelLayout(Size size, int count) => new(new LayoutRect(Inset + 1, HeaderHeight + 1,
        Math.Max(0, size.Width - 2 * (Inset + 1)), Math.Max(0, size.Height - HeaderHeight - Inset - 2)), count);

    internal Rect? PanelBounds(ComponentItem item, Size areaSize)
    {
        if (Area.SidebarEdge != SidebarEdge.None || item.LayoutMode != ComponentLayoutMode.Fill) return null;
        var index = Array.IndexOf(_panels, item);
        var incoming = index < 0;
        var layout = PanelLayout(areaSize, PanelCount + (incoming ? 1 : 0));
        var slot = layout.Slot(incoming ? PanelCount : index + BoardSlots);
        var bounds = new Rect(slot.X, slot.Y, slot.Width, slot.Height);
        if (_host.Registry.ResolveVariant(item.DefinitionId, item.RequestedVariant, sidebar: false).Variant == ComponentVariant.Panel)
            return bounds;

        // Keep the page and its position in the tiled layout. A card used as a
        // fallback keeps its own aspect ratio instead of becoming a stretched panel.
        var definition = _host.GetDefinition(item);
        var scale = Math.Min(_scale, Math.Min(bounds.Width / definition.Width, bounds.Height / definition.Height));
        var fallback = new Rect(0, 0, definition.Width * scale, definition.Height * scale);
        return bounds.CenterRect(fallback);
    }

    internal bool IsPanelSwitcher(Visual? source) => source == _panelSwitch ||
        source is not null && Avalonia.VisualTree.VisualExtensions.IsVisualAncestorOf(_panelSwitch, source);

    public void SetScale(double scale)
    {
        if (_scale == scale) return;
        _scale = scale;
        _gridOverlay.Unit = Wonder.Extensibility.Contracts.ComponentGrid.Unit * scale;
        _gridOverlay.InvalidateVisual();
        foreach (var component in Components.Values) component.SetScale(scale);
    }

    public void SetRuntimeVisible(bool visible)
    {
        if (GetValue(PluginBoardView.HostVisibleProperty) != visible)
            SetValue(PluginBoardView.HostVisibleProperty, visible);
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
        var panel = PanelBounds(view.Item, areaSize);
        view.SetAreaPresentation(Area.SidebarEdge != SidebarEdge.None, areaSize.Width, panel?.Size);
        if (panel.HasValue) return panel.Value;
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

    public Size GetComponentFootprint(ComponentItem item) => PanelBounds(item, Bounds.Size)?.Size ??
        ComponentView.GetFootprint(_host, item, Bounds.Width, _scale, Area.SidebarEdge != SidebarEdge.None);

    public void PositionComponents(Size size)
    {
        _gridOverlay.Origin = new Point(size.Width / 2 + Area.CenterX - Inset - 1, size.Height / 2 + Area.CenterY - HeaderHeight - 1);
        _gridOverlay.InvalidateVisual();
        _centerOverlay.Origin = new Point(size.Width / 2 + Area.CenterX - 1, size.Height / 2 + Area.CenterY - HeaderHeight - 1);
        _centerOverlay.InvalidateVisual();
        var hasPanels = _panels.Length > 0 && Area.SidebarEdge == SidebarEdge.None;
        var layout = PanelLayout(size, Math.Max(1, PanelCount));
        var paged = hasPanels && layout.IsPaged;
        var active = ActivePanelIndex;
        _panelSwitch.IsVisible = paged;
        if (paged)
        {
            var label = $"面板 {active + 1}/{PanelCount} ›";
            if (!Equals(_panelSwitch.Content, label)) _panelSwitch.Content = label;
        }
        if (BoardView is { } board)
        {
            board.IsVisible = !paged || active == 0;
            var slot = layout.Slot(0);
            board.Margin = hasPanels ? new Thickness(slot.X - 1, 0, Math.Max(0, size.Width - 1 - slot.X - slot.Width),
                Math.Max(0, size.Height - 1 - slot.Y - slot.Height)) : default;
        }
        foreach (var view in Components.Values)
        {
            var index = hasPanels ? Array.IndexOf(_panels, view.Item) : -1;
            // Free shortcuts retain their own transient emphasis z-order above the fill layer.
            if (index >= 0) view.ZIndex = -1;
            else if (view.ZIndex == -1) view.ZIndex = 0;
            view.IsVisible = index < 0 || !paged || index + BoardSlots == active;
            var rect = ComponentRect(view, size);
            view.Width = rect.Width;
            view.Height = rect.Height;
            Canvas.SetLeft(view, rect.X - Inset - 1);
            Canvas.SetTop(view, rect.Y - HeaderHeight - 1);
        }
    }
}
