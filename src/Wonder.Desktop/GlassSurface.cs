// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Wonder.Desktop;

/// <summary>A soft reflection beneath the content, brightest along the edge nearest the pointer.</summary>
internal sealed class GlassSurface : Decorator
{
    private readonly Geometry? _outline;
    private readonly RadialGradientBrush _light = new()
    {
        RadiusX = new RelativeScalar(105, RelativeUnit.Absolute),
        RadiusY = new RelativeScalar(105, RelativeUnit.Absolute),
        GradientStops = { new GradientStop(Colors.White, 0), new GradientStop(Color.FromArgb(0, 255, 255, 255), 1) }
    };
    private readonly Pen _edge;
    private bool _lit;

    public GlassSurface(Control input, Geometry? outline = null)
    {
        _outline = outline;
        _edge = new Pen(_light, 1.4);
        input.AddHandler(PointerMovedEvent, Track, RoutingStrategies.Bubble, handledEventsToo: true);
        input.PointerEntered += Track;
        input.PointerExited += (_, _) => ClearReflection();
        DetachedFromVisualTree += (_, _) => ClearReflection();
    }

    private void Track(object? sender, PointerEventArgs e)
    {
        if (e.Pointer.Type == PointerType.Touch) return;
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
            WonderMaterials.StyleChanged += InvalidateVisual;
        }
        _light.Center = _light.GradientOrigin = center;
        if (WonderMaterials.IsGlass) InvalidateVisual();
    }

    private void ClearReflection()
    {
        if (!_lit) return;
        _lit = false;
        WonderMaterials.StyleChanged -= InvalidateVisual;
        if (WonderMaterials.IsGlass) InvalidateVisual();
    }

    public override void Render(DrawingContext context)
    {
        base.Render(context);
        if (!_lit || !WonderMaterials.IsGlass) return;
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
