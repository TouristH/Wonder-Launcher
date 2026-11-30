// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Wonder.Workspace;

namespace Wonder.Desktop;

public sealed partial class WorkspaceView
{
    private readonly LandingOutline _landingOutline = new();
    private ComponentDrag? _incomingDrag;
    private DragDropEffects _incomingEffects;

    // Outside stroke stays visible when a native floating preview covers the exact footprint.
    private sealed class LandingOutline : Control
    {
        private readonly Pen _edge = new(Palette.Accent, 1.5);
        private readonly DispatcherTimer _settleTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
        private readonly Stopwatch _settleClock = new();
        private double _outset = 1.5;

        public LandingOutline()
        {
            Name = "ComponentLandingOutline";
            IsHitTestVisible = IsVisible = false;
            UseLayoutRounding = false;
            ZIndex = 405;
            _settleTimer.Tick += (_, _) =>
            {
                var t = Math.Min(1, _settleClock.Elapsed.TotalMilliseconds / 150);
                if (t >= 1 || !WonderMaterials.IsGlass) { Hide(); return; }
                var remaining = (1 - t) * (1 - t);
                _outset = .5 + 2 * remaining;
                Opacity = .9 * remaining;
                InvalidateVisual();
            };
            DetachedFromVisualTree += (_, _) => Hide();
        }

        public void Show(Rect bounds)
        {
            if (_settleTimer.IsEnabled) Hide();
            IsVisible = true;
            Opacity = .9;
            Arrange(bounds);
        }

        public void Settle(Rect bounds)
        {
            if (!WonderMaterials.IsGlass || !ButtonClickRipples.AnimationsEnabled() || bounds.Width <= 0 || bounds.Height <= 0) { Hide(); return; }
            Show(bounds);
            _settleClock.Restart();
            _settleTimer.Start();
        }

        public void Hide()
        {
            _settleTimer.Stop();
            _settleClock.Reset();
            _outset = 1.5;
            IsVisible = false;
        }

        public override void Render(DrawingContext context)
        {
            var rect = new Rect(Bounds.Size);
            using (context.PushOpacity(.09)) context.DrawRectangle(Palette.Accent, null, rect, 8, 8);
            context.DrawRectangle(null, _edge, rect.Inflate(_outset), 8 + _outset, 8 + _outset);
        }
    }

    private Size ComponentFootprint(ComponentItem item, Area? area, double areaWidth) => ComponentView.GetFootprint(
        Components.GetDefinition(item), areaWidth, ComponentScale,
        area?.SidebarEdge is not null and not SidebarEdge.None && Components.Registry.Find(item.DefinitionId)?.SidebarEntry is not null);

    internal void ConfigureComponentPreview(ComponentView preview, PixelPoint screenPoint)
    {
        var point = this.PointToClient(screenPoint);
        var area = new Rect(Bounds.Size).Contains(point) && AreaAt(point) is { } id ? Document.FindArea(id) : null;
        ConfigureComponentPreview(preview, area);
    }

    private void ConfigureComponentPreview(ComponentView preview, Area? area) =>
        preview.SetAreaPresentation(area?.SidebarEdge is not null and not SidebarEdge.None,
            area == null ? double.NaN : GetAreaBounds(area.Id).Width);

    private void ArrangeComponentDrop(LayoutSnapshot snapshot, Size size)
    {
        var gesture = _gesture;
        ComponentItem item;
        Area? source;
        Point pointer, anchor, center;
        bool effectAccepted;
        if (gesture is { Active: true, Component: { } moving })
        {
            if (gesture.CapturedLibrary != null)
            {
                _landingOutline.Hide();
                _dragText.Foreground = Palette.Accent;
                _dragText.Text = "松开移除此快捷方式 · Esc 取消";
                return;
            }
            item = moving;
            source = Document.FindArea(gesture.AreaId!);
            pointer = gesture.Last;
            anchor = gesture.Motion?.Position ?? pointer;
            center = DragCenter(gesture);
            effectAccepted = true;
        }
        else if (_incomingDrag is { } incoming)
        {
            item = incoming.Item;
            source = incoming.Source;
            anchor = pointer = _libraryPointer;
            center = anchor + incoming.GrabOffset * ComponentScale;
            effectAccepted = _incomingEffects.HasFlag(incoming.Effect);
        }
        else return;

        var target = AreaAt(anchor, snapshot) is { } id ? Document.FindArea(id) : null;
        if (gesture != null) gesture.TargetAreaId = target?.Id;
        var allowed = effectAccepted && new Rect(size).Contains(pointer) && CanPlaceComponent(source, target);
        SetComponentDropHint(source, target, allowed);

        var bounds = target == null ? new LayoutRect(0, 0, size.Width, size.Height) : snapshot.Areas[target.Id];
        var landing = ComponentLanding(item, center, target, bounds).Bounds;
        if (_libraryPreview != null)
        {
            _libraryPreview.SetAreaPresentation(target?.SidebarEdge is not null and not SidebarEdge.None, bounds.Width);
            _libraryPreview.Opacity = allowed ? .85 : .55;
            _libraryPreview.Arrange(landing);
        }
        if (allowed) _landingOutline.Show(landing);
        else _landingOutline.Hide();
    }

    private void SetComponentDropHint(Area? source, Area? target, bool allowed)
    {
        _dragText.Foreground = allowed ? Palette.Accent : Palette.Error;
        _dragText.Text = (allowed, source, target) switch
        {
            (false, _, { Components.Count: >= 24 }) when source != target => "功能区已满 · 松开取消",
            (false, _, _) => "此处无法放置 · 松开取消",
            (_, null, null) => "松开创建功能区并放置快捷方式",
            (_, null, _) => "松开创建快捷方式",
            _ when _gesture is { } gesture && gesture.Last == gesture.Start => "拖入功能区放置 · Esc 取消",
            _ => "松开放入功能区 · Esc 取消"
        };
    }
}
