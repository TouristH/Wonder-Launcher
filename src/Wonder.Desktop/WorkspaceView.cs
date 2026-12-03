// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Wonder.Workspace;
using Wonder.Desktop.Components;
using Wonder.Extensibility.Contracts;

namespace Wonder.Desktop;

public sealed partial class WorkspaceView : Panel
{
    public const int HoldMilliseconds = LauncherSettings.DefaultHoldDelayMilliseconds;
    public WorkspaceDocument Document { get; private set; }
    public LayoutSnapshot Snapshot => MeasureWorkspace(Bounds.Size);
    public event EventHandler? Changed;
    public event EventHandler? HelpRequested;
    internal event EventHandler<DragEventArgs>? ExternalDrag;
    public event Action? ComponentLibraryRequested;
    public event Action? SettingsRequested;
    public void OpenSettings() { CancelGesture(); SettingsRequested?.Invoke(); }
    internal ComponentHost Components { get; }
    // Divider resizing temporarily changes the model until release or cancellation.
    internal bool HasPendingGesture => _gesture is not null;
    private bool _runtimeVisible = true;
    internal ComponentLibraryView? ComponentLibraryDropTarget { get; set; }
    private readonly Dictionary<string, AreaView> _areas = new();
    private readonly Dictionary<string, Border> _splitters = new();
    private readonly DispatcherTimer _holdTimer;
    private readonly DispatcherTimer _componentDragTimer = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Border _dragLabel;
    private readonly TextBlock _dragText;
    private Gesture? _gesture;
    private ComponentView? _dragPreview;
    private FloatingComponentPreview? _floatingPreview;
    private ComponentView? _libraryPreview;
    private Point _libraryPointer;
    private string? _hoveredSplitId;
    private bool _finishing;
    private bool _disposed;
    private AreaRenameWindow? _renameDialog;
    private LauncherSettings _settings = new();
    internal double ComponentScale => _settings.ComponentScalePercent / 100d;

    public void ApplySettings(LauncherSettings settings)
    {
        settings.Validate();
        var previous = _settings;
        _settings = settings;
        if (previous.HoldDelayMilliseconds == settings.HoldDelayMilliseconds &&
            previous.SidebarCloseDelayMilliseconds == settings.SidebarCloseDelayMilliseconds &&
            previous.SidebarExtent == settings.SidebarExtent &&
            previous.ComponentScalePercent == settings.ComponentScalePercent &&
            previous.WorkspacePadding == settings.WorkspacePadding &&
            previous.SnapComponentsToGrid == settings.SnapComponentsToGrid &&
            previous.ShowAreaNumbers == settings.ShowAreaNumbers)
            return;
        CancelGesture();
        ClearLibraryDrop();
        FinishSidebarAnimation();
        foreach (var area in _areas.Values)
        {
            area.ShowNumber(settings.ShowAreaNumbers);
            area.ShowGrid(false);
            area.SetScale(settings.ComponentScalePercent / 100d);
        }
        _holdTimer.Interval = TimeSpan.FromMilliseconds(settings.HoldDelayMilliseconds);
        _sidebarCloseTimer.Stop();
        _sidebarCloseTimer.Interval = TimeSpan.FromMilliseconds(settings.SidebarCloseDelayMilliseconds);
        ScheduleSidebarClose();
        InvalidateArrange();
    }

    public WorkspaceView(WorkspaceDocument document) : this(document, null) { }

    internal WorkspaceView(WorkspaceDocument document, string? dataDirectory, ComponentRegistry? registry = null)
    {
        Components = new ComponentHost(OpenSettings, NotifyChanged, dataDirectory, registry);
        document.EnsureLibrary(Components.Registry.Definitions.Select(definition => definition.Id));
        Document = document;
        Background = Brushes.Transparent;
        Focusable = true;
        ClipToBounds = true;
        _dragText = new TextBlock { FontSize = 12, Foreground = Palette.Accent };
        _dragLabel = new Border { Child = _dragText, Background = Palette.Raised, BorderBrush = Palette.LineStrong, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), Padding = new Thickness(12, 8), IsHitTestVisible = false, IsVisible = false };
        foreach (var overlay in new[] { _dragLabel, _areaPlacementPreview })
            overlay.Bind(Border.BoxShadowProperty, overlay.GetResourceObservable(Wonder.UI.Avalonia.WonderThemeResources.ElevationKey));
        _holdTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(HoldMilliseconds) };
        _holdTimer.Tick += (_, _) => ActivateGesture();
        _componentDragTimer.Tick += (_, _) => AdvanceComponentDrag();
        InitializeSidebars();
        AddHandler(PointerPressedEvent, Pressed, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, Moved, RoutingStrategies.Tunnel, true);
        AddHandler(PointerReleasedEvent, Released, RoutingStrategies.Tunnel, true);
        AddHandler(KeyDownEvent, KeyPressed, RoutingStrategies.Tunnel);
        PointerCaptureLost += (_, _) => { if (!_finishing) CancelGesture(); };
        ContextRequested += OpenContextMenu;
        PointerExited += (_, _) => { _hoveredSplitId = null; UpdateHighlights(); };
        DetachedFromVisualTree += (_, _) => { CancelGesture(); FinishSidebarAnimation(); };
        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragEnterHandler(this, ComponentDragOver);
        DragDrop.AddDragOverHandler(this, ComponentDragOver);
        DragDrop.AddDragLeaveHandler(this, (_, _) =>
        {
            _sidebarPointer = new Point(-1, -1);
            ClearLibraryDrop();
            ScheduleSidebarClose();
        });
        DragDrop.AddDropHandler(this, DropComponent);
        Rebuild();
    }

    internal void SetRuntimeVisible(bool visible)
    {
        _runtimeVisible = visible;
        foreach (var area in _areas.Values) area.SetRuntimeVisible(visible && area.IsVisible);
    }

    internal void DisposeComponents()
    {
        _disposed = true;
        CancelGesture();
        ClearLibraryDrop();
        foreach (var area in _areas.Values) area.Dispose();
        Components.Dispose();
    }

    public Rect GetComponentBounds(string componentId)
    {
        if (_gesture is { Active: true, Component: not null } && _gesture.Component.Id == componentId)
            return PreviewBounds(_gesture);
        var snapshot = Snapshot;
        foreach (var (areaId, view) in _areas)
            if (view.Components.TryGetValue(componentId, out var component) && snapshot.Areas.TryGetValue(areaId, out var bounds))
                return ComponentBounds(view, component, bounds);
        return default;
    }

    /// <summary>Replaces the layout, retaining current applications and importing sources referenced by the new shortcuts.</summary>
    public void ReplaceDocument(WorkspaceDocument document)
    {
        CancelGesture();
        document.EnsureLibrary();
        var requestedApplications = document.Library.ToArray();
        var requestedIds = document.Areas.SelectMany(area => area.Components).Select(item => item.ApplicationId).ToHashSet();
        var applications = new List<ComponentItem>(Document.Library);
        foreach (var application in requestedApplications)
        {
            if (!requestedIds.Contains(application.Id)) continue;
            var existing = applications.FirstOrDefault(item => item.Id == application.Id);
            if (existing is not null && existing.DefinitionId != application.DefinitionId)
                throw new InvalidDataException("应用标识与现有组件定义冲突。");
            if (existing is null) applications.Add(application);
        }
        document.Library = applications;
        document.EnsureLibrary(Components.Registry.Definitions.Select(definition => definition.Id));
        if (document != Document)
            foreach (var component in _areas.Values.SelectMany(area => area.Components.Values))
                component.CancelDeferredVariantChange();
        Document = document;
        Rebuild();
        ComponentLibraryDropTarget?.RefreshItems(Document.Library.ToArray());
        NotifyChanged();
        ObserveInteraction("workspace.replace", "工作区");
    }

    public void CancelGesture()
    {
        var gesture = _gesture;
        if (gesture == null) return;
        ObserveGesture(gesture, "cancel");
        if (gesture.CenterArea is { } centerArea)
        {
            centerArea.CenterX = gesture.OriginalX;
            centerArea.CenterY = gesture.OriginalY;
        }
        if (gesture.Component != null)
        {
            gesture.Component.X = gesture.OriginalX;
            gesture.Component.Y = gesture.OriginalY;
        }
        if (gesture.Split != null) gesture.Split.Ratio = gesture.OriginalRatio;
        // A pending short press may still belong to a child Button. Cancel its
        // pressed state too, while leaving another control's capture untouched.
        if (gesture.Pointer.Captured is Visual captured && captured.GetVisualAncestors().Contains(this))
        {
            _finishing = true;
            gesture.Pointer.Capture(null);
            _finishing = false;
        }
        EndGesture();
        InvalidateArrange();
    }

    public ContextMenu CreateWorkspaceMenu(string? areaId = null, string? componentId = null)
    {
        var menu = new ContextMenu();
        var area = areaId == null ? null : Document.FindArea(areaId);
        var items = new List<Control> { Menu("组件库…", () => ComponentLibraryRequested?.Invoke()), Menu("设置…", OpenSettings), new Separator() };
        if (componentId != null && area != null)
        {
            if (area.Components.FirstOrDefault(c => c.Id == componentId) is { } shortcut)
            {
                items.Add(VariantMenu(area, shortcut));
            }
            items.Add(Menu("移除这个组件", () =>
            {
                if (area.Components.FirstOrDefault(c => c.Id == componentId) is { } item) RemoveShortcut(item);
            }));
            items.Add(new Separator());
        }
        if (area != null)
        {
            items.Add(Menu("重命名功能区…", () => UiOperation.Start(() => RenameAreaAsync(area), () => _disposed)));
            items.Add(Menu("整理组件到可见范围", () => RecoverComponents(area)));
            items.Add(Menu(_centerAreaId == area.Id ? "结束中心拖动" : "拖动工作区中心", () => EditCenter(_centerAreaId == area.Id ? null : area)));
            items.Add(Menu("重置工作区中心", () => ResetCenter(area)));
            if (BuildSidebarMenu(area) is { } sidebarMenu) items.Add(sidebarMenu);
            items.Add(new Separator());
            items.Add(Menu("左右拆分功能区", () => AddArea(area.Id, SplitAxis.Horizontal)));
            items.Add(Menu("上下拆分功能区", () => AddArea(area.Id, SplitAxis.Vertical)));
            items.Add(Menu(area.PluginBoardDefinitionId is null ? "移除此功能区" : "移除工作台并保留组件", () =>
            {
                if (area.PluginBoardDefinitionId is not null) Document.ReleasePluginBoardArea(area);
                else Document.RemoveArea(area.Id);
                CommitStructure();
                ObserveInteraction("area.remove", area.Title);
            }));
            items.Add(new Separator());
        }
        else
        {
            items.Add(Menu("添加功能区", () => AddArea(null, SplitAxis.Horizontal)));
            if (Document.Root is not null) items.Add(Menu("添加上下功能区", () => AddArea(null, SplitAxis.Vertical)));
        }
        items.Add(Menu("导出布局预设…", () => UiOperation.Start(() => ChoosePresetFileAsync(export: true), () => _disposed), !_choosingPreset));
        items.Add(Menu("导入布局预设…", () => UiOperation.Start(() => ChoosePresetFileAsync(export: false), () => _disposed), !_choosingPreset));
        if (Components.Registry.Find(ComponentIds.Launch) is not null && Components.Registry.Find(ComponentIds.Instances) is not null)
            items.Add(Menu("内置布局 · 启动与实例…", () => UiOperation.Start(ChooseLaunchPresetAsync, () => _disposed), !_choosingPreset));
        items.Add(Menu("恢复默认布局", RestoreDefaultLayout));
        items.Add(Menu("清空框架", () => ReplaceDocument(WorkspaceDocument.CreateEmpty())));
        items.Add(new Separator());
        items.Add(Menu("操作说明", () => HelpRequested?.Invoke(this, EventArgs.Empty)));
        menu.ItemsSource = items;
        return menu;
    }

    private MenuItem VariantMenu(Area area, ComponentItem shortcut)
    {
        var supported = Components.Registry.SupportedVariants(shortcut.DefinitionId);
        var selection = Components.Registry.ResolveVariant(shortcut.DefinitionId, shortcut.RequestedVariant, area.SidebarEdge != SidebarEdge.None);
        var choices = new List<MenuItem> { Choice(null) };
        choices.AddRange(supported.Select(variant => Choice(variant)));
        if (shortcut.RequestedVariant is { } saved && !supported.Contains(saved))
            choices.Add(Choice(saved, available: false));
        var status = selection.Reason switch
        {
            VariantSelectionReason.MissingDefinition => "缺少组件定义，已保留原快捷方式",
            VariantSelectionReason.Unsupported => "当前使用卡片，已保留请求的形态",
            VariantSelectionReason.LegacySidebar => "侧栏沿用此组件的默认外观",
            VariantSelectionReason.Sidebar when shortcut.RequestedVariant != ComponentVariant.Compact => "侧栏临时显示紧凑形态",
            _ => null
        };
        if (status is not null) choices.Add(new MenuItem { Header = status, IsEnabled = false });
        return new MenuItem { Header = "快捷方式形态", ItemsSource = choices };

        MenuItem Choice(ComponentVariant? variant, bool available = true)
        {
            var label = variant switch
            {
                ComponentVariant.Compact => "紧凑", ComponentVariant.Icon => "图标", ComponentVariant.Bar => "横条",
                ComponentVariant.Card => "卡片", ComponentVariant.Panel => "面板", _ => "应用默认形态"
            };
            var choice = Menu(available ? label : label + "（暂不可用）", () => ChangeComponentVariant(area, shortcut, variant), available);
            choice.ToggleType = MenuItemToggleType.Radio;
            choice.IsChecked = shortcut.RequestedVariant == variant;
            return choice;
        }
    }

    private void RestoreDefaultLayout()
    {
        var preset = WorkspacePreset.Capture("默认布局", WorkspaceDocument.CreateDefault());
        var reference = preset.Applications.Single();
        var settings = Document.Library.First(application => application.DefinitionId == reference.DefinitionId);
        ReplaceDocument(preset.Prepare(Document, new Dictionary<string, string> { [reference.Id] = settings.Id }));
    }

    internal bool ChangeComponentVariant(Area area, ComponentItem item, ComponentVariant? variant)
    {
        if (_disposed || !_areas.TryGetValue(area.Id, out var view) || view.Area != area ||
            !view.Components.TryGetValue(item.Id, out var component) || component.Item != item || !area.Components.Contains(item) ||
            variant is { } selected && !Components.Registry.SupportedVariants(item.DefinitionId).Contains(selected))
            return false;
        if (item.RequestedVariant == variant)
        {
            component.CancelDeferredVariantChange();
            return false;
        }
        if (component.DeferVariantChangeDuringComposition(() => ChangeComponentVariant(area, item, variant))) return true;
        CancelGesture();
        ClearLibraryDrop();
        item.RequestedVariant = variant;
        view.RefreshPanelSlots();
        if (item.LayoutMode == ComponentLayoutMode.Fill) view.SelectPanel(item);
        InvalidateMeasure();
        NotifyChanged();
        ObserveInteraction("component.variant", Components.GetDefinition(item).Title, variant?.ToString() ?? "default");
        return true;
    }

    private async Task RenameAreaAsync(Area area)
    {
        if (_renameDialog != null) { _renameDialog.Activate(); return; }
        if (TopLevel.GetTopLevel(this) is not Window owner || Document.FindArea(area.Id) != area) return;
        CancelGesture();
        ContextMenu?.Close();
        var document = Document;
        var dialog = new AreaRenameWindow(area.Title) { FontFamily = owner.FontFamily };
        _renameDialog = dialog;
        try
        {
            var title = await dialog.ShowDialog<string?>(owner);
            if (_disposed || title == null || title == area.Title || Document != document || Document.FindArea(area.Id) != area) return;
            area.Title = title;
            CommitStructure();
            ObserveInteraction("area.rename", area.Title);
        }
        finally { _renameDialog = null; }
    }

    private void AddArea(string? id, SplitAxis axis)
    {
        if (Document.Areas.Count() >= 12) return;
        var area = Document.AddArea(id, axis);
        CommitStructure();
        ObserveInteraction("area.add", area.Title, axis.ToString());
    }

    internal bool ContainsShortcut(ComponentItem shortcut) => Document.Areas.Any(area => area.Components.Contains(shortcut));

    internal bool RemoveShortcut(ComponentItem shortcut)
    {
        var area = Document.Areas.FirstOrDefault(area => area.Components.Contains(shortcut));
        if (area == null) return false;
        CancelGesture();
        area.Components.Remove(shortcut);
        CommitStructure();
        ObserveInteraction("component.remove", Components.GetDefinition(shortcut).Title, area.Title);
        return true;
    }

    private sealed record ComponentDrag(ComponentItem Item, ComponentGrabAnchor Anchor, Area? Source, bool UsesFloatingPreview)
    {
        public DragDropEffects Effect => Source is null ? DragDropEffects.Copy : DragDropEffects.Move;
    }

    private ComponentDrag? GetComponentDrag(IDataTransfer data)
    {
        if (data.TryGetValue(WorkspaceComponentTransfer.Format) is { } move && move.Source == this && move.Document == Document &&
            Document.Areas.FirstOrDefault(area => area.Components.Contains(move.Shortcut)) is { } source)
            return new ComponentDrag(move.Shortcut, move.Anchor, source, move.UsesFloatingPreview);
        if (data.TryGetValue(LibraryComponentTransfer.Format) is { } copy && Document.Library.Contains(copy.Application))
            return new ComponentDrag(copy.Application, copy.Anchor, null, copy.UsesFloatingPreview);
        return null;
    }

    private bool CanDropComponent(ComponentDrag data, Point point, out Area? area)
    {
        area = AreaAt(point) is { } id ? Document.FindArea(id) : null;
        return new Rect(Bounds.Size).Contains(point) && CanPlaceComponent(data.Source, area);
    }

    private bool CanPlaceComponent(Area? source, Area? target) => target == null
        ? Document.Root == null && source == null : target == source || target.Components.Count < 24;

    private void ComponentDragOver(object? sender, DragEventArgs e)
    {
        var data = GetComponentDrag(e.DataTransfer);
        if (data == null) { HandleExternalDrag(e); return; }
        CancelGesture();
        var point = e.GetPosition(this);
        var allowed = ShowComponentDrop(data, point, e.DragEffects);
        e.DragEffects = allowed ? data.Effect : DragDropEffects.None;
        e.Handled = true;
    }

    private bool ShowComponentDrop(ComponentDrag data, Point point, DragDropEffects effects)
    {
        UpdateSidebarHover(point);
        var allowed = CanDropComponent(data, point, out var target) && effects.HasFlag(data.Effect);
        if (!new Rect(Bounds.Size).Contains(point)) { ClearLibraryDrop(); return false; }
        if (!data.UsesFloatingPreview && _libraryPreview?.Item != data.Item)
        {
            ClearLibraryDrop();
            _libraryPreview = CreateLibraryPreview(data.Item);
            Children.Add(_libraryPreview);
        }
        _libraryPointer = point;
        _incomingDrag = data;
        _incomingEffects = effects;
        SetComponentDropHint(data.Source, target, allowed);
        _dragLabel.IsVisible = true;
        UpdateHighlights();
        InvalidateMeasure();
        return allowed;
    }

    private void HandleExternalDrag(DragEventArgs e)
    {
        ClearLibraryDrop();
        ExternalDrag?.Invoke(this, e);
        if (!e.Handled) e.DragEffects = DragDropEffects.None;
    }

    internal void UpdateCapturedLibraryDrag(ComponentItem application, ComponentGrabAnchor anchor, PixelPoint screenPoint, bool floating)
    {
        var point = this.PointToClient(screenPoint);
        if (!new Rect(Bounds.Size).Contains(point) || !Document.Library.Contains(application))
        {
            ClearLibraryDrop();
            return;
        }
        ShowComponentDrop(new ComponentDrag(application, anchor, null, floating), point, DragDropEffects.Copy);
    }

    internal bool DropCapturedLibraryDrag(ComponentItem application, ComponentGrabAnchor anchor, PixelPoint screenPoint)
    {
        ClearLibraryDrop();
        var data = new ComponentDrag(application, anchor, null, false);
        var point = this.PointToClient(screenPoint);
        if (!Document.Library.Contains(application) || !CanDropComponent(data, point, out var target) ||
            TopLevel.GetTopLevel(this) is not Window window || !X11FloatingPreview.IsWindowAt(window, screenPoint)) return false;
        PlaceComponentDrop(data, point, target);
        return true;
    }

    internal ComponentView CreateLibraryPreview(ComponentItem application)
    {
        var preview = new ComponentView(application, Components, preview: true, livePreview: true)
            { Opacity = .85, ZIndex = 400, UseLayoutRounding = false };
        preview.SetScale(ComponentScale);
        preview.SetSelected(true);
        return preview;
    }

    private (Rect Bounds, Vector Offset) ComponentLanding(ComponentItem item, Point pointer, ComponentGrabAnchor anchor, Area? target, LayoutRect area)
    {
        if (target is not null && _areas.TryGetValue(target.Id, out var targetView) &&
            targetView.PanelBounds(item, new Size(area.Width, area.Height)) is { } panel)
            return (panel.Translate(new Vector(area.X, area.Y)), new Vector(item.X, item.Y));
        var size = ComponentFootprint(item, target, area.Width);
        var selection = Components.Registry.ResolveVariant(item.DefinitionId, item.RequestedVariant,
            target?.SidebarEdge is not null and not SidebarEdge.None);
        var stored = new Vector(item.X, item.Y);
        if (item.LayoutMode != ComponentLayoutMode.Fill)
        {
            var center = pointer + anchor.OffsetFor(selection.Variant, size, ComponentScale);
            var offset = PlacementOffset(item, target, area, size, center.X - area.X - area.Width / 2, center.Y - area.Y - area.Height / 2);
            stored = new Vector(offset.X - (target?.CenterX ?? 0), offset.Y - (target?.CenterY ?? 0));
        }
        var desktop = Components.GetDefinition(item).Desktop;
        var rect = AreaView.ComponentRect(new Size(area.Width, area.Height), size, stored.X + (target?.CenterX ?? 0), stored.Y + (target?.CenterY ?? 0),
            selection.Entry is not null ? AreaView.Inset + 1 : desktop.StretchToAreaWidth ? desktop.HorizontalMargin : null);
        return (rect.Translate(new Vector(area.X, area.Y)), stored);
    }

    private void DropComponent(object? sender, DragEventArgs e)
    {
        var data = GetComponentDrag(e.DataTransfer);
        if (data == null) { HandleExternalDrag(e); return; }
        var point = e.GetPosition(this);
        var allowed = CanDropComponent(data, point, out var target) && e.DragEffects.HasFlag(data.Effect);
        e.DragEffects = allowed ? data.Effect : DragDropEffects.None;
        e.Handled = true;
        ClearLibraryDrop();
        if (!allowed) return;
        PlaceComponentDrop(data, point, target);
    }

    private void PlaceComponentDrop(ComponentDrag data, Point point, Area? target)
    {
        CancelGesture();
        var area = target ?? Document.AddArea();
        var item = data.Source is null ? Document.CreateShortcut(data.Item) : data.Item;
        var definition = Components.GetDefinition(item);
        var bounds = GetAreaBounds(area.Id);
        var placed = ComponentLanding(item, point, data.Anchor, area, bounds);
        item.X = placed.Offset.X;
        item.Y = placed.Offset.Y;
        if (data.Source != area)
        {
            data.Source?.Components.Remove(item);
            area.Components.Add(item);
        }
        CommitStructure();
        if (item.LayoutMode == ComponentLayoutMode.Fill) _areas[area.Id].SelectPanel(item);
        _landingOutline.Settle(GetComponentBounds(item.Id), LandingGeometry(item, area));
        ObserveInteraction(data.Source == null ? "component.add" : "component.drag.end", definition.Title, area.Title);
    }

    internal void ClearLibraryDrop()
    {
        if (_libraryPreview != null)
        {
            Children.Remove(_libraryPreview);
            _libraryPreview.Dispose();
        }
        _libraryPreview = null;
        if (_incomingDrag != null && _gesture == null) _landingOutline.Hide();
        _incomingDrag = null;
        if (_gesture == null) _dragLabel.IsVisible = false;
        UpdateHighlights();
        InvalidateArrange();
    }

    private void RecoverComponents(Area area)
    {
        var bounds = GetAreaBounds(area.Id);
        foreach (var view in _areas[area.Id].Components.Values)
        {
            if (view.Item.LayoutMode == ComponentLayoutMode.Fill) continue;
            var position = PlacementOffset(view.Item, area, bounds, view.Footprint, view.Item.X + area.CenterX, view.Item.Y + area.CenterY);
            view.Item.X = position.X - area.CenterX;
            view.Item.Y = position.Y - area.CenterY;
        }
        InvalidateArrange();
        NotifyChanged();
        ObserveInteraction("area.arrange", area.Title);
    }

    private void CommitStructure()
    {
        CancelGesture();
        Rebuild();
        NotifyChanged();
    }

    private static MenuItem Menu(string header, Action action, bool enabled = true)
    {
        var item = new MenuItem { Header = header, IsEnabled = enabled };
        item.Click += (_, _) => action();
        return item;
    }

    private void NotifyChanged() => Changed?.Invoke(this, EventArgs.Empty);

    private void Rebuild(IReadOnlySet<string>? changedDefinitions = null)
    {
        FinishSidebarAnimation();
        ClearLibraryDrop();
        foreach (var area in Document.Areas.Where(area => area.PluginBoardPaused && area.Components.Count == 0).ToArray())
            Document.RemoveArea(area.Id);
        var currentAreas = Document.Areas.ToArray();
        var retained = currentAreas.ToHashSet();
        foreach (var view in _areas.Values.Where(view => !retained.Contains(view.Area)).ToArray())
        {
            view.Dispose();
            Children.Remove(view);
            _areas.Remove(view.Area.Id);
        }
        if (Document.FindArea(_centerAreaId ?? "") is null) _centerAreaId = null;
        var index = 0;
        foreach (var area in currentAreas)
        {
            var isNew = !_areas.TryGetValue(area.Id, out var view);
            if (view is null)
            {
                view = new AreaView(area, index, Components, _settings.ShowAreaNumbers);
                _areas.Add(area.Id, view);
                Children.Insert(index, view);
            }
            else if (Children[index] != view)
                Children.Move(Children.IndexOf(view), index);
            var registration = area.PluginBoardPaused ? null : GetAreaBoard(area);
            if (!ReferenceEquals(registration, view.BoardRegistration))
                view.SetBoard(registration, () => ClosePluginBoardArea(area));
            view.RefreshContents(index, isNew ? null : changedDefinitions);
            index++;
            view.SetScale(_settings.ComponentScalePercent / 100d);
            view.ShowCenter(area.Id == _centerAreaId);
            view.ShowGrid(false);
        }
        var splitIds = new HashSet<string>(StringComparer.Ordinal);
        void AddSplits(LayoutNode? node)
        {
            if (node == null || node.Area != null) return;
            splitIds.Add(node.Id);
            var horizontal = node.Axis == SplitAxis.Horizontal;
            if (!_splitters.TryGetValue(node.Id, out var divider))
            {
                divider = new Border { Background = Brushes.Transparent, ZIndex = 1,
                    Child = new Border { Background = Palette.Line, CornerRadius = new CornerRadius(2), IsHitTestVisible = false } };
                ToolTip.SetTip(divider, "按住整条分隔边拖动，即可调整大小");
                _splitters.Add(node.Id, divider);
                Children.Add(divider);
            }
            var line = (Border)divider.Child!;
            var cursorType = horizontal ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth;
            if (divider.Cursor is null || (line.Width == 2) != horizontal) divider.Cursor = new Cursor(cursorType);
            line.Width = horizontal ? 2 : double.NaN;
            line.Height = horizontal ? double.NaN : 2;
            line.HorizontalAlignment = horizontal ? HorizontalAlignment.Center : HorizontalAlignment.Stretch;
            line.VerticalAlignment = horizontal ? VerticalAlignment.Stretch : VerticalAlignment.Center;
            AddSplits(node.First);
            AddSplits(node.Second);
        }
        AddSplits(Document.Root);
        foreach (var id in _splitters.Keys.Where(id => !splitIds.Contains(id)).ToArray())
        {
            Children.Remove(_splitters[id]);
            _splitters.Remove(id);
        }
        RebuildSidebars();
        if (_dragLabel.Parent is null)
        {
            Children.Add(_areaPlacementPreview);
            Children.Add(_landingOutline);
            _dragLabel.ZIndex = 500;
            Children.Add(_dragLabel);
        }
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = new Size(double.IsFinite(availableSize.Width) ? availableSize.Width : 1000,
            double.IsFinite(availableSize.Height) ? availableSize.Height : 650);
        LayoutSnapshot? snapshot = null;
        foreach (var child in Children)
        {
            // Board controls wrap inside their own partition; the rest of the desktop is a canvas.
            if (child is AreaView { BoardView: not null } area)
            {
                snapshot ??= MeasureWorkspace(size);
                child.Measure(ToRect(snapshot.Areas[area.Area.Id]).Size);
            }
            else child.Measure(availableSize);
        }
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var snapshot = MeasureWorkspace(finalSize);
        UpgradePreviewCoordinates(snapshot, finalSize);
        // Hover expansion and window resizing can change the target under a stationary
        // pointer. Keep intent, feedback and release behavior on the same displayed frame.
        if (_gesture is { Active: true, Component: null, Split: null, CenterArea: null } areaGesture)
        {
            UpdateAreaDrop(areaGesture);
            UpdateHighlights();
        }
        foreach (var (id, view) in _areas)
        {
            var rect = ToRect(snapshot.Areas[id]);
            view.IsVisible = view.Area.SidebarEdge == SidebarEdge.None || IsSidebarContentVisible(id);
            view.SetRuntimeVisible(_runtimeVisible && view.IsVisible);
            view.Opacity = view.Area.SidebarEdge == SidebarEdge.None ? 1 : SidebarContentOpacity(id);
            view.ZIndex = id == _expandedSidebarId ? 200 : 0;
            view.PositionComponents(rect.Size);
            // Divider movement and sidebar animation can change a partition during arrange alone.
            if (view.BoardView is not null) view.Measure(rect.Size);
            view.Arrange(rect);
        }
        foreach (var (id, view) in _splitters)
        {
            view.IsVisible = snapshot.Splits.ContainsKey(id);
            if (view.IsVisible) view.Arrange(SplitHitBounds(id, snapshot));
        }
        ArrangeSidebars(snapshot);
        ArrangeAreaPlacementPreview(snapshot, finalSize);
        ArrangeComponentDrop(snapshot, finalSize);
        if (_gesture != null)
        {
            if (_dragPreview != null) _dragPreview.Arrange(PreviewBounds(_gesture));
            var size = _dragLabel.DesiredSize;
            _dragLabel.Arrange(new Rect(Math.Clamp(_gesture.Last.X + 18, 0, Math.Max(0, finalSize.Width - size.Width)), Math.Clamp(_gesture.Last.Y + 18, 0, Math.Max(0, finalSize.Height - size.Height)), size.Width, size.Height));
        }
        if (_gesture == null && _dragLabel.IsVisible)
        {
            var size = _dragLabel.DesiredSize;
            _dragLabel.Arrange(new Rect(Math.Clamp(_libraryPointer.X + 18, 0, Math.Max(0, finalSize.Width - size.Width)),
                Math.Clamp(_libraryPointer.Y + 18, 0, Math.Max(0, finalSize.Height - size.Height)), size.Width, size.Height));
        }
        return finalSize;
    }

    private void Pressed(object? sender, PointerPressedEventArgs e)
    {
        if (_gesture != null || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var position = e.GetPosition(this);
        if (TryPressCenter(e, position)) return;
        _sidebarPointer = position;
        var snapshot = Snapshot;
        var gesture = new Gesture { Pointer = e.Pointer, Trigger = e, Start = position, Last = position };
        gesture.InitialSnapshot = snapshot;
        var resizingSidebar = PrepareSidebarResize(gesture, position);
        foreach (var (id, bounds) in snapshot.Splits)
            if (!resizingSidebar && !IsOverExpandedSidebar(position) && SplitHitBounds(id, snapshot).Contains(position))
            {
                gesture.Split = Document.FindNode(id);
                gesture.OriginalRatio = gesture.Split!.Ratio;
                gesture.SplitBounds = NodeBounds(gesture.Split, snapshot);
                gesture.DividerStart = gesture.Split.Axis == SplitAxis.Horizontal ? bounds.X : bounds.Y;
                break;
            }
        if (gesture.Split == null)
        {
            gesture.AreaId = AreaAt(position, snapshot);
            if (gesture.AreaId == null) return;
            var area = _areas[gesture.AreaId];
            if (area.IsPanelSwitcher(e.Source as Visual)) return;
            if (HitComponent(area, snapshot.Areas[gesture.AreaId], position, out var componentBounds) is { } view)
            {
                if (!view.CanStartDrag(new Point(position.X - componentBounds.X, position.Y - componentBounds.Y))) return;
                gesture.Component = view.Item;
                gesture.OriginalX = view.Item.X;
                gesture.OriginalY = view.Item.Y;
                gesture.ComponentBounds = componentBounds;
                gesture.Anchor = ComponentGrabAnchor.At(view.EffectiveVariant, position, componentBounds, componentBounds.Size / ComponentScale);
                var motion = Components.GetDefinition(view.Item).Desktop;
                if (motion.DragDelayMilliseconds > 0 || motion.MaximumDragTiltDegrees > 0)
                {
                    gesture.Motion = new ComponentDragMotion(position, motion.DragDelayMilliseconds, motion.MaximumDragTiltDegrees);
                    gesture.MotionClock = Stopwatch.StartNew();
                }
            }
            if (gesture.Component == null)
            {
                var bounds = GetAreaBounds(gesture.AreaId);
                if (position.Y > bounds.Y + AreaView.HeaderHeight)
                {
                    if (area.BoardView is null) Focus();
                    return;
                }
                Focus();
            }
            if (gesture.Component == null) area.Highlight(false, false, true);
        }
        _gesture = gesture;
        if (gesture.Split != null || gesture.Motion != null)
        {
            e.Handled = true;
            ActivateGesture();
        }
        else _holdTimer.Start();
    }

    private void ActivateGesture()
    {
        _holdTimer.Stop();
        if (_gesture == null || _gesture.Aborted) return;
        if (_gesture.Split != null) FinishSidebarAnimation();
        _gesture.Active = true;
        ObserveGesture(_gesture, "start");
        _gesture.Pointer.Capture(this);
        if (_gesture.Component != null)
        {
            // Weighted cards use one unclipped, rotated workspace preview on every platform.
            // Ordinary shortcuts retain their native cross-window preview and drag behavior.
            if (_gesture.Motion == null && _gesture.Pointer.Type == PointerType.Mouse)
                _floatingPreview = FloatingComponentPreview.TryShow(this, _gesture.Component, _gesture.Anchor);
            if (_floatingPreview == null)
            {
                _dragPreview = CreateLibraryPreview(_gesture.Component);
                Children.Insert(Children.Count - 1, _dragPreview);
            }
            _areas[_gesture.AreaId!].Components[_gesture.Component.Id].Opacity = _gesture.Motion == null ? .2 : 0;
            _gesture.TargetAreaId = _gesture.AreaId;
            if (_gesture.Motion != null) _componentDragTimer.Start();
        }
        Focus();
        Cursor = new Cursor(_gesture.Split != null ? (_gesture.Split.Axis == SplitAxis.Horizontal ? StandardCursorType.SizeWestEast : StandardCursorType.SizeNorthSouth) : StandardCursorType.SizeAll);
        _dragText.Text = _gesture.SidebarArea != null ? "松开保持侧边栏 · Esc 取消" : _gesture.Split != null ? "调整大小 · Esc 取消" : _gesture.Component != null ? "拖入功能区放置 · Esc 取消" : "拖到目标边缘摆放，中央交换 · Esc 取消";
        _dragText.Foreground = Palette.Accent;
        _dragLabel.IsVisible = true;
        UpdateHighlights();
        InvalidateMeasure();
        // Keep the mouse capture on X11. Its XDND source requires another motion after
        // starting to find a target and consumes Escape without cancelling the drag.
        _gesture.CapturedAcrossWindows = _gesture.Motion == null && _gesture.Component != null && _gesture.Pointer.Type == PointerType.Mouse &&
            OperatingSystem.IsLinux() && TopLevel.GetTopLevel(this)?.TryGetPlatformHandle()?.HandleDescriptor == "XID";
    }

    private void Moved(object? sender, PointerEventArgs e)
    {
        UpdateSidebarHover(e.GetPosition(this));
        var gesture = _gesture;
        if (gesture == null)
        {
            var snapshot = Snapshot;
            _hoveredSplitId = IsOverExpandedSidebar(e.GetPosition(this)) ? null : snapshot.Splits.Keys.FirstOrDefault(id => SplitHitBounds(id, snapshot).Contains(e.GetPosition(this)));
            UpdateHighlights();
            return;
        }
        if (e.Pointer.Id != gesture.Pointer.Id) return;
        gesture.Last = e.GetPosition(this);
        gesture.Motion?.Record(gesture.Last, gesture.MotionClock!.Elapsed.TotalMilliseconds);
        var delta = gesture.Last - gesture.Start;
        if (!gesture.Active)
        {
            if (!gesture.Aborted && delta.X * delta.X + delta.Y * delta.Y > 49)
            {
                gesture.Aborted = true;
                _holdTimer.Stop();
                // Capture loss clears a native button's pressed state, preventing an accidental click.
                gesture.Pointer.Capture(this);
                UpdateHighlights();
            }
            return;
        }
        e.Handled = true;
        if (gesture.CenterArea is { } centerArea)
        {
            centerArea.CenterX = Math.Clamp(gesture.OriginalX + delta.X, -1_000_000, 1_000_000);
            centerArea.CenterY = Math.Clamp(gesture.OriginalY + delta.Y, -1_000_000, 1_000_000);
        }
        else if (gesture.SidebarArea != null)
        {
            ResizeExpandedSidebar(gesture);
        }
        else if (gesture.Component != null && gesture.AreaId != null)
        {
            var library = ComponentLibraryAt(gesture.Last, gesture.CapturedAcrossWindows);
            if (gesture.CapturedAcrossWindows || gesture.Motion != null)
            {
                if (gesture.CapturedLibrary != library) gesture.CapturedLibrary?.ClearCapturedWorkspaceDrag();
                gesture.CapturedLibrary = library;
                library?.ShowCapturedWorkspaceDrag(gesture.Component, gesture.Anchor, this.PointToScreen(gesture.Last), _floatingPreview != null);
                if (_dragPreview != null) _dragPreview.IsVisible = library == null;
            }
            else if (library != null)
            {
                UiOperation.Start(() => StartNativeShortcutDragAsync(gesture), () => _disposed);
                return;
            }
        }
        else if (gesture.Split != null)
        {
            var horizontal = gesture.Split.Axis == SplitAxis.Horizontal;
            var length = (horizontal ? gesture.SplitBounds.Width : gesture.SplitBounds.Height) - 10;
            var origin = horizontal ? gesture.SplitBounds.X : gesture.SplitBounds.Y;
            var offset = horizontal ? delta.X : delta.Y;
            if (length > 0) gesture.Split.Ratio = Math.Clamp((gesture.DividerStart - origin + offset) / length, .01, .99);
            FindSidebarCollapse(gesture, gesture.DividerStart - origin + offset, length);
        }
        else UpdateAreaDrop(gesture);
        ObserveGesture(gesture, "move");
        UpdateHighlights();
        InvalidateArrange();
    }

    private void AdvanceComponentDrag()
    {
        if (_gesture is not { Active: true, Motion: { } motion, MotionClock: { } clock } gesture) return;
        motion.Advance(clock.Elapsed.TotalMilliseconds);
        if (_dragPreview != null)
        {
            _dragPreview.RenderTransformOrigin = RelativePoint.Center;
            _dragPreview.RenderTransform = new RotateTransform(motion.TiltDegrees);
        }
        InvalidateArrange();
    }

    private ComponentLibraryView? ComponentLibraryAt(Point point, bool checkX11, bool releasing = false)
    {
        var target = ComponentLibraryDropTarget;
        if (target == null || TopLevel.GetTopLevel(target) is not Window { IsVisible: true } window ||
            window.WindowState == WindowState.Minimized) return null;
        var screenPoint = this.PointToScreen(point);
        if (!new Rect(target.Bounds.Size).Contains(target.PointToClient(screenPoint))) return null;
        if (checkX11 && !(_floatingPreview?.IsX11WindowAt(window, screenPoint) ??
            (!releasing || X11FloatingPreview.IsWindowAt(window, screenPoint)))) return null;
        return target;
    }

    private async Task StartNativeShortcutDragAsync(Gesture gesture)
    {
        using var preview = _floatingPreview;
        _floatingPreview = null;
        var data = new DataTransfer();
        data.Add(DataTransferItem.Create(WorkspaceComponentTransfer.Format,
            new WorkspaceComponentTransfer(this, gesture.Component!, gesture.Anchor, preview != null)));
        // Release local capture before entering the native drag. A valid drop in either
        // window decides the outcome, including a return to a different workspace area.
        EndGesture();
        using var hoverSuppression = HoverTipBehavior.SuppressForNativeDrag();
        try
        {
            var effect = await DragDrop.DoDragDropAsync(gesture.Trigger, data, DragDropEffects.Move);
            ObserveGesture(gesture, effect == DragDropEffects.None ? "cancel" : "end");
        }
        finally { ClearLibraryDrop(); }
    }


    private void Released(object? sender, PointerReleasedEventArgs e)
    {
        var gesture = _gesture;
        if (gesture == null || e.Pointer.Id != gesture.Pointer.Id) return;
        var active = gesture.Active;
        gesture.Last = e.GetPosition(this);
        e.Handled = active || gesture.Aborted;
        if (active && (gesture.CapturedAcrossWindows || gesture.Motion != null) && gesture.Component is { } dragged)
        {
            if (ComponentLibraryAt(gesture.Last, checkX11: gesture.CapturedAcrossWindows, releasing: true) != null)
            {
                ObserveGesture(gesture, "end", "组件库");
                EndGesture();
                RemoveShortcut(dragged);
                return;
            }
            if (gesture.CapturedAcrossWindows && (TopLevel.GetTopLevel(this) is not Window window || !X11FloatingPreview.IsWindowAt(window, this.PointToScreen(gesture.Last))))
            {
                CancelGesture();
                return;
            }
        }
        if (gesture.CenterArea is { } centerArea)
        {
            var changed = centerArea.CenterX != gesture.OriginalX || centerArea.CenterY != gesture.OriginalY;
            ObserveGesture(gesture, "end");
            EndGesture();
            if (changed) NotifyChanged();
            return;
        }
        if (active && CommitSidebarGesture(gesture)) return;
        if (active && gesture.Split == null && !new Rect(Bounds.Size).Contains(e.GetPosition(this)))
        {
            CancelGesture();
            return;
        }
        var transferred = false;
        if (active && gesture.Component != null)
        {
            var targetId = AreaAt(gesture.Motion?.Position ?? gesture.Last);
            var source = Document.FindArea(gesture.AreaId!)!;
            var target = targetId == null ? null : Document.FindArea(targetId);
            if (target == null || !CanPlaceComponent(source, target))
            {
                CancelGesture();
                return;
            }
            var bounds = GetAreaBounds(target.Id);
            var placed = ComponentLanding(gesture.Component, gesture.Motion?.Position ?? gesture.Last, gesture.Anchor, target, bounds);
            gesture.TargetAreaId = targetId;
            if (source == target && ((gesture.Motion?.Position ?? gesture.Last) == gesture.Start ||
                (gesture.OriginalX == placed.Offset.X && gesture.OriginalY == placed.Offset.Y)))
            {
                ObserveGesture(gesture, "end", target.Title);
                EndGesture();
                return;
            }
            gesture.Component.X = placed.Offset.X;
            gesture.Component.Y = placed.Offset.Y;
            if (source != target)
            {
                source.Components.Remove(gesture.Component);
                target.Components.Add(gesture.Component);
                transferred = true;
            }
        }
        var rearranged = false;
        var movingArea = gesture.Component == null && gesture.Split == null;
        if (active && movingArea && gesture.AreaId is { } sourceId)
        {
            // Re-evaluate the release point, even if no final PointerMoved arrived.
            UpdateAreaDrop(gesture);
            if (gesture.TargetAreaId is { } targetId)
                rearranged = gesture.Placement is { } placement
                    ? Document.MoveArea(sourceId, targetId, placement)
                    : Document.SwapAreas(sourceId, targetId);
        }
        ObserveGesture(gesture, "end", gesture.Placement?.ToString() ?? Document.FindArea(gesture.TargetAreaId ?? "")?.Title);
        EndGesture();
        if (rearranged || transferred) Rebuild();
        if (transferred && gesture.Component?.LayoutMode == ComponentLayoutMode.Fill && gesture.TargetAreaId is { } panelArea)
            _areas[panelArea].SelectPanel(gesture.Component);
        if (active && gesture.Component is { } moved)
            _landingOutline.Settle(GetComponentBounds(moved.Id), LandingGeometry(moved, Document.FindArea(gesture.TargetAreaId!)));
        if (active && (!movingArea || rearranged)) NotifyChanged();
    }

    private void EndGesture()
    {
        var sidebarReturn = _gesture?.SidebarArea is { SidebarEdge: not SidebarEdge.None } ? Snapshot : null;
        _holdTimer.Stop();
        _componentDragTimer.Stop();
        var pointer = _gesture?.Pointer;
        _gesture?.CapturedLibrary?.ClearCapturedWorkspaceDrag();
        if (_gesture?.Component != null && _gesture.AreaId != null)
            _areas[_gesture.AreaId].Components[_gesture.Component.Id].Opacity = 1;
        if (_dragPreview != null) { Children.Remove(_dragPreview); _dragPreview.Dispose(); _dragPreview = null; }
        _floatingPreview?.Dispose();
        _floatingPreview = null;
        _gesture = null;
        _landingOutline.Hide();
        if (sidebarReturn != null) StartSidebarAnimation(sidebarReturn);
        _dragLabel.IsVisible = false;
        Cursor = Cursor.Default;
        UpdateHighlights();
        _finishing = true;
        if (pointer?.Captured == this) pointer.Capture(null);
        _finishing = false;
        InvalidateArrange();
        ScheduleSidebarClose();
    }

    private void UpdateHighlights()
    {
        UpdateAreaPlacementPreview();
        foreach (var (id, view) in _areas)
        {
            var draggingArea = _gesture is { Active: true, Component: null, Split: null, CenterArea: null };
            view.Highlight(draggingArea && id == _gesture!.AreaId,
                draggingArea && id != _gesture!.AreaId && id == _gesture.TargetAreaId,
                placement: draggingArea ? _gesture!.Placement : null);
            foreach (var component in view.Components.Values)
                component.SetSelected(_gesture is { Active: true } && component.Item == _gesture.Component);
        }
        foreach (var (id, border) in _splitters)
        {
            var selected = _gesture is { Active: true, Split: not null } && id == _gesture.Split.Id;
            var highlighted = selected || _gesture == null && id == _hoveredSplitId;
            border.Background = highlighted ? Palette.Active : Brushes.Transparent;
            if (border.Child is Border line) line.Background = highlighted ? Palette.Accent : Palette.Line;
        }
    }

    private void KeyPressed(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            if (_gesture is null && _centerAreaId is null && e.Source is Visual source &&
                (source is PluginBoardView || source.FindAncestorOfType<PluginBoardView>() is not null)) return;
            CancelGesture();
            EditCenter(null);
            e.Handled = true;
        }
        else if (e.Key == Key.F1) { HelpRequested?.Invoke(this, EventArgs.Empty); e.Handled = true; }
        else if (e.Key == Key.F10 && e.KeyModifiers.HasFlag(KeyModifiers.Shift))
        {
            if (IsTextInput(e.Source as Visual)) return;
            var context = ContextFor(e.Source as Visual);
            ContextMenu = CreateWorkspaceMenu(context.AreaId, context.ComponentId);
            ContextMenu.Open(this);
            ObserveInteraction("context.open", Document.FindArea(context.AreaId ?? "")?.Title ?? "工作区", "keyboard");
            e.Handled = true;
        }
    }

    private void OpenContextMenu(object? sender, ContextRequestedEventArgs e)
    {
        if (IsTextInput(e.Source as Visual)) return;
        CancelGesture();
        var context = ContextFor(e.Source as Visual);
        var hasPosition = e.TryGetPosition(this, out var position);
        var areaId = context.AreaId;
        var componentId = context.ComponentId;
        if (hasPosition)
        {
            var snapshot = Snapshot;
            areaId = AreaAt(position, snapshot) ?? areaId;
            componentId = areaId is not null && snapshot.Areas.TryGetValue(areaId, out var bounds)
                ? HitComponent(_areas[areaId], bounds, position, out _)?.Item.Id : null;
        }
        ContextMenu = CreateWorkspaceMenu(areaId, componentId);
        ContextMenu.Open(this);
        ObserveInteraction("context.open", Document.FindArea(areaId ?? "")?.Title ?? "工作区");
        e.Handled = true;
    }

    private static bool IsTextInput(Visual? source) => source is TextBox ||
        source?.GetVisualAncestors().OfType<TextBox>().Any() == true;

    private string? AreaAt(Point point) => AreaAt(point, Snapshot);

    private string? AreaAt(Point point, LayoutSnapshot snapshot)
    {
        if (_expandedSidebarId is { } id && _areas.TryGetValue(id, out var expanded) && expanded.Area.SidebarEdge != SidebarEdge.None &&
            snapshot.Areas.TryGetValue(id, out var bounds) && ToRect(bounds).Contains(point)) return id;
        foreach (var (areaId, rect) in snapshot.Areas)
            if (ToRect(rect).Contains(point) && _areas.TryGetValue(areaId, out var view) && view.Area.SidebarEdge == SidebarEdge.None)
                return areaId;
        return null;
    }
    private static Rect ComponentBounds(AreaView area, ComponentView view, LayoutRect bounds)
    {
        var rect = area.ComponentRect(view, new Size(bounds.Width, bounds.Height));
        return new Rect(rect.X + bounds.X, rect.Y + bounds.Y, rect.Width, rect.Height);
    }

    private static ComponentView? HitComponent(AreaView area, LayoutRect bounds, Point position, out Rect componentBounds)
    {
        componentBounds = default;
        var content = new Rect(bounds.X + AreaView.Inset + 1, bounds.Y + AreaView.HeaderHeight + 1,
            Math.Max(0, bounds.Width - 2 * AreaView.Inset - 2), Math.Max(0, bounds.Height - AreaView.HeaderHeight - AreaView.Inset - 2));
        if (!content.Contains(position)) return null;
        foreach (var view in area.ComponentsInHitOrder())
        {
            if (!view.IsVisible) continue;
            var rect = ComponentBounds(area, view, bounds);
            if (!rect.Contains(position) || !view.IsHitAt(new Point(position.X - rect.X, position.Y - rect.Y))) continue;
            componentBounds = rect;
            return view;
        }
        return null;
    }

    private Rect SplitHitBounds(string id, LayoutSnapshot snapshot)
    {
        var rect = ToRect(snapshot.Splits[id]);
        var horizontal = Document.FindNode(id)!.Axis == SplitAxis.Horizontal;
        return horizontal ? new Rect(rect.X - 4, rect.Y, rect.Width + 8, rect.Height)
            : new Rect(rect.X, rect.Y - 4, rect.Width, rect.Height + 8);
    }

    private static (double X, double Y) ClampOffset(LayoutRect area, Size component, double x, double y)
    {
        var topLeft = WorkspaceLayout.FromCenterOffset(area.Width, area.Height, component.Width, component.Height, x, y);
        var originX = AreaView.Inset + 1;
        var originY = AreaView.HeaderHeight + 1;
        var visible = WorkspaceLayout.ClampComponent(topLeft.X - originX, topLeft.Y - originY,
            component.Width, component.Height, area.Width - 2 * originX, area.Height - originY - AreaView.Inset - 1);
        return WorkspaceLayout.ToCenterOffset(area.Width, area.Height, component.Width, component.Height,
            originX + visible.X, originY + visible.Y);
    }

    private (double X, double Y) PlacementOffset(ComponentItem item, Area? target, LayoutRect area, Size size, double x, double y)
    {
        var clamped = ClampOffset(area, size, x, y);
        if (Components.GetDefinition(item).Desktop.StretchToAreaWidth)
            clamped.X = 0;
        if (!_settings.SnapComponentsToGrid || !Components.GetDefinition(item).Desktop.SnapToGrid) return clamped;
        var unit = ComponentGrid.Unit * ComponentScale;
        var left = area.Width / 2 + clamped.X - size.Width / 2;
        var top = area.Height / 2 + clamped.Y - size.Height / 2;
        left = SnapWithin(left, AreaView.Inset + 1, Math.Max(AreaView.Inset + 1, area.Width - AreaView.Inset - 1 - size.Width),
            area.Width / 2 + (target?.CenterX ?? 0), unit);
        top = SnapWithin(top, AreaView.HeaderHeight + 1, Math.Max(AreaView.HeaderHeight + 1, area.Height - AreaView.Inset - 1 - size.Height),
            area.Height / 2 + (target?.CenterY ?? 0), unit);
        return WorkspaceLayout.ToCenterOffset(area.Width, area.Height, size.Width, size.Height, left, top);
    }

    private static double SnapWithin(double value, double minimum, double maximum, double origin, double unit)
    {
        var first = Math.Ceiling((minimum - origin) / unit);
        var last = Math.Floor((maximum - origin) / unit);
        // Small regions may contain no complete grid position; retaining visibility takes priority.
        if (first > last) return Math.Clamp(value, minimum, maximum);
        return origin + Math.Clamp(Math.Round((value - origin) / unit, MidpointRounding.AwayFromZero), first, last) * unit;
    }

    private void UpgradePreviewCoordinates(LayoutSnapshot snapshot, Size viewport)
    {
        if (Document.Version != 1 || viewport.Width <= 0 || viewport.Height <= 0) return;
        foreach (var (id, area) in _areas)
        {
            var bounds = snapshot.Areas[id];
            var width = Math.Max(0, bounds.Width - 2 * AreaView.Inset - 2);
            var height = Math.Max(0, bounds.Height - AreaView.HeaderHeight - AreaView.Inset - 2);
            foreach (var view in area.Components.Values)
            {
                // Version 1 did not store the viewport. Convert its visible position
                // once at the first real layout, using the same former clamping rule.
                var scale = Math.Min(1, Math.Min(width / view.Footprint.Width, height / view.Footprint.Height));
                var oldWidth = view.Footprint.Width * scale;
                var oldHeight = view.Footprint.Height * scale;
                var oldPosition = WorkspaceLayout.ClampComponent(view.Item.X, view.Item.Y, oldWidth, oldHeight, width, height);
                var offset = WorkspaceLayout.ToCenterOffset(bounds.Width, bounds.Height, oldWidth, oldHeight,
                    AreaView.Inset + 1 + oldPosition.X, AreaView.HeaderHeight + 1 + oldPosition.Y);
                view.Item.X = offset.X;
                view.Item.Y = offset.Y;
            }
        }
        Document.Version = 2;
        NotifyChanged();
    }
    private (string? AreaId, string? ComponentId) ContextFor(Visual? source)
    {
        if (source == null) return (null, null);
        var ancestors = source.GetVisualAncestors().Prepend(source).ToHashSet();
        foreach (var (id, area) in _areas)
            if (ancestors.Contains(area))
                return (id, area.Components.FirstOrDefault(pair => ancestors.Contains(pair.Value)).Key);
        foreach (var (id, tab) in _sidebarTabs)
            if (ancestors.Contains(tab)) return (id, null);
        return (null, null);
    }
    private static Rect ToRect(LayoutRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);
    private Rect PreviewBounds(Gesture gesture)
    {
        var pointer = gesture.Motion?.Position ?? gesture.Last;
        var targetId = AreaAt(pointer);
        var target = targetId == null ? null : Document.FindArea(targetId);
        if (_dragPreview != null) ConfigureComponentPreview(_dragPreview, target);
        if (gesture.Component is not { } item || target is null)
            return gesture.ComponentBounds.Translate(pointer - gesture.Start);

        var bounds = GetAreaBounds(target.Id);
        var selection = Components.Registry.ResolveVariant(item.DefinitionId, item.RequestedVariant, target.SidebarEdge != SidebarEdge.None);
        var options = Components.GetDefinition(item).Desktop;
        if (selection.Variant != gesture.Anchor.Variant || item.LayoutMode == ComponentLayoutMode.Fill ||
            selection.Entry is not null || options.StretchToAreaWidth || (_settings.SnapComponentsToGrid && options.SnapToGrid))
            return ComponentLanding(item, pointer, gesture.Anchor, target, bounds).Bounds;

        var size = ComponentFootprint(item, target, bounds.Width);
        var center = pointer + gesture.Anchor.OffsetFor(selection.Variant, size, ComponentScale);
        return new Rect(center.X - size.Width / 2, center.Y - size.Height / 2, size.Width, size.Height);
    }

    private static Rect NodeBounds(LayoutNode node, LayoutSnapshot snapshot)
    {
        if (node.Area != null) return ToRect(snapshot.Areas[node.Area.Id]);
        return NodeBounds(node.First!, snapshot).Union(NodeBounds(node.Second!, snapshot));
    }

    private sealed class Gesture
    {
        public required IPointer Pointer;
        public required PointerPressedEventArgs Trigger;
        public Point Start, Last;
        public ComponentDragMotion? Motion;
        public Stopwatch? MotionClock;
        public bool Active, Aborted;
        public bool CapturedAcrossWindows;
        public long LastObservation;
        public ComponentLibraryView? CapturedLibrary;
        public string? AreaId, TargetAreaId;
        public AreaPlacement? Placement;
        public ComponentItem? Component;
        public LayoutNode? Split;
        public double OriginalX, OriginalY, OriginalRatio, DividerStart;
        public Rect SplitBounds;
        public Rect ComponentBounds;
        public ComponentGrabAnchor Anchor;
        public LayoutSnapshot? InitialSnapshot;
        public Area? CollapseArea, SidebarArea;
        public Area? CenterArea;
        public SidebarEdge CollapseEdge;
        public double InitialSidebarExtent, SidebarPreviewExtent;
    }
}
