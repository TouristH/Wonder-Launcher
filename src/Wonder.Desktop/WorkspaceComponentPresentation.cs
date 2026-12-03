// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Wonder.UI;
using Wonder.UI.Avalonia;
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
        private static readonly MotionPreset SettleMotion = new(TimeSpan.FromMilliseconds(150), MotionEasing.QuadraticOut);
        private readonly MotionChannel _settle = WonderMotion.CreateChannel();
        private double _outset = 1.5;
        private Geometry? _sourceOutline;
        private Geometry? _scaledOutline;
        private Size _outlineSize;

        public LandingOutline()
        {
            Name = "ComponentLandingOutline";
            IsHitTestVisible = IsVisible = false;
            UseLayoutRounding = false;
            ZIndex = 405;
            DetachedFromVisualTree += (_, _) => Hide();
        }

        public void Show(Rect bounds, Geometry? outline)
        {
            if (_settle.IsPlaying) Hide();
            if (_sourceOutline != outline || _outlineSize != bounds.Size)
            {
                _sourceOutline = outline;
                _outlineSize = bounds.Size;
                _scaledOutline = outline is null ? null : WonderGeometry.AtSize(outline, bounds.Size);
                InvalidateVisual();
            }
            IsVisible = true;
            Opacity = .9;
            Arrange(bounds);
        }

        public void Settle(Rect bounds, Geometry? outline)
        {
            if (!WonderMaterials.IsGlass || !ButtonClickRipples.AnimationsEnabled() || bounds.Width <= 0 || bounds.Height <= 0) { Hide(); return; }
            Show(bounds, outline);
            _settle.Play(SettleMotion, progress =>
            {
                var remaining = 1 - progress;
                _outset = .5 + 2 * remaining;
                Opacity = .9 * remaining;
                InvalidateVisual();
            }, Hide, static () => WonderMaterials.IsGlass);
        }

        public void Hide()
        {
            _settle.Cancel();
            _outset = 1.5;
            IsVisible = false;
        }

        public override void Render(DrawingContext context)
        {
            if (_scaledOutline is not null)
            {
                using (context.PushOpacity(.09)) context.DrawGeometry(Palette.Accent, null, _scaledOutline);
                _edge.Thickness = 2 * _outset + 1.5;
                context.DrawGeometry(null, _edge, _scaledOutline);
                return;
            }
            _edge.Thickness = 1.5;
            var rect = new Rect(Bounds.Size);
            using (context.PushOpacity(.09)) context.DrawRectangle(Palette.Accent, null, rect, 8, 8);
            context.DrawRectangle(null, _edge, rect.Inflate(_outset), 8 + _outset, 8 + _outset);
        }
    }

    private Geometry? LandingGeometry(ComponentItem item, Area? target)
    {
        var sidebar = target?.SidebarEdge is not null and not SidebarEdge.None;
        var variant = Components.Registry.ResolveVariant(item.DefinitionId, item.RequestedVariant, sidebar);
        return Components.GetOutline(item, variant.Variant)?.Geometry;
    }

    private Size ComponentFootprint(ComponentItem item, Area? area, double areaWidth) => ComponentView.GetFootprint(
        Components, item, areaWidth, ComponentScale, area?.SidebarEdge is not null and not SidebarEdge.None);

    internal void ConfigureComponentPreview(ComponentView preview, PixelPoint screenPoint)
    {
        var point = this.PointToClient(screenPoint);
        var area = new Rect(Bounds.Size).Contains(point) && AreaAt(point) is { } id ? Document.FindArea(id) : null;
        ConfigureComponentPreview(preview, area);
    }

    private void ConfigureComponentPreview(ComponentView preview, Area? area)
    {
        var bounds = area == null ? default : GetAreaBounds(area.Id);
        var panel = area is not null && _areas.TryGetValue(area.Id, out var view)
            ? view.PanelBounds(preview.Item, new Size(bounds.Width, bounds.Height)) : null;
        preview.SetAreaPresentation(area?.SidebarEdge is not null and not SidebarEdge.None,
            area == null ? double.NaN : bounds.Width, panel?.Size);
    }

    private void ArrangeComponentDrop(LayoutSnapshot snapshot, Size size)
    {
        var gesture = _gesture;
        ComponentItem item;
        Area? source;
        Point pointer, position;
        ComponentGrabAnchor grab;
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
            position = gesture.Motion?.Position ?? pointer;
            grab = gesture.Anchor;
            effectAccepted = true;
        }
        else if (_incomingDrag is { } incoming)
        {
            item = incoming.Item;
            source = incoming.Source;
            position = pointer = _libraryPointer;
            grab = incoming.Anchor;
            effectAccepted = _incomingEffects.HasFlag(incoming.Effect);
        }
        else return;

        var target = AreaAt(position, snapshot) is { } id ? Document.FindArea(id) : null;
        if (gesture != null) gesture.TargetAreaId = target?.Id;
        var allowed = effectAccepted && new Rect(size).Contains(pointer) && CanPlaceComponent(source, target);
        SetComponentDropHint(source, target, allowed);

        var bounds = target == null ? new LayoutRect(0, 0, size.Width, size.Height) : snapshot.Areas[target.Id];
        var landing = ComponentLanding(item, position, grab, target, bounds).Bounds;
        if (_libraryPreview != null)
        {
            ConfigureComponentPreview(_libraryPreview, target);
            _libraryPreview.Opacity = allowed ? .85 : .55;
            _libraryPreview.Arrange(landing);
        }
        if (allowed) _landingOutline.Show(landing, LandingGeometry(item, target));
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
