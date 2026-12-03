// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Wonder.UI.Avalonia;

/// <summary>A soft reflection beneath the content, brightest along the edge nearest the pointer.</summary>
public sealed class GlassSurface : Decorator
{
    private readonly Control _input;
    private readonly MotionClock _clock;
    private readonly Geometry? _outline;
    private readonly RadialGradientBrush _light = new()
    {
        RadiusX = new RelativeScalar(105, RelativeUnit.Absolute),
        RadiusY = new RelativeScalar(105, RelativeUnit.Absolute),
        GradientStops = { new GradientStop(Colors.White, 0), new GradientStop(Color.FromArgb(0, 255, 255, 255), 1) }
    };
    private readonly Pen _edge;
    private bool _lit;
    private WonderSurfaceMaterials? _materials;

    public GlassSurface(Control input, MotionClock clock, Geometry? outline = null)
    {
        _input = input ?? throw new ArgumentNullException(nameof(input));
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _outline = outline;
        _edge = new Pen(_light, 1.4);
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _input.AddHandler(PointerMovedEvent, Track, RoutingStrategies.Bubble, handledEventsToo: true);
        _input.PointerEntered += Track;
        _input.PointerExited += Exit;
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _input.RemoveHandler(PointerMovedEvent, Track);
        _input.PointerEntered -= Track;
        _input.PointerExited -= Exit;
        ClearReflection();
        base.OnDetachedFromVisualTree(e);
    }

    private void Exit(object? sender, PointerEventArgs e) => ClearReflection();

    private void Track(object? sender, PointerEventArgs e)
    {
        if (e.Pointer.Type == PointerType.Touch || _clock.Policy.Mode != MotionMode.Standard) return;
        var point = e.GetPosition(this);
        if (!new Rect(Bounds.Size).Contains(point) || _outline?.FillContains(point) == false)
        {
            ClearReflection();
            return;
        }
        var center = new RelativePoint(point, RelativeUnit.Absolute);
        if (_lit && center == _light.Center) return;
        if (!_lit)
        {
            _lit = true;
            RefreshMaterials();
            ResourcesChanged += LocalResourcesChanged;
            _clock.Changed += MotionChanged;
        }
        _light.Center = _light.GradientOrigin = center;
        if (_materials?.IsGlass == true) InvalidateVisual();
    }

    private void LocalResourcesChanged(object? sender, ResourcesChangedEventArgs e) => RefreshMaterials();

    private void RefreshMaterials()
    {
        var materials = WonderThemeResources.Find(this)?.Materials;
        if (ReferenceEquals(materials, _materials)) return;
        if (_materials is not null) _materials.StyleChanged -= InvalidateVisual;
        _materials = materials;
        if (_materials is not null) _materials.StyleChanged += InvalidateVisual;
        InvalidateVisual();
    }

    private void MotionChanged()
    {
        if (_clock.Policy.Mode != MotionMode.Standard) ClearReflection();
    }

    private void ClearReflection()
    {
        if (!_lit) return;
        _lit = false;
        if (_materials is not null) _materials.StyleChanged -= InvalidateVisual;
        _materials = null;
        ResourcesChanged -= LocalResourcesChanged;
        _clock.Changed -= MotionChanged;
        InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (!_lit || _materials?.IsGlass != true) return;
        var rect = new Rect(Bounds.Size).Deflate(1);
        if (rect.Width <= 0 || rect.Height <= 0) return;
        using (context.PushOpacity(.09))
            Draw(_light, null);
        using (context.PushOpacity(.7))
            Draw(null, _edge);

        void Draw(IBrush? fill, IPen? edge)
        {
            if (_outline is not null) context.DrawGeometry(fill, edge, _outline);
            else context.DrawRectangle(fill, edge, rect, 11, 11);
        }
    }
}
