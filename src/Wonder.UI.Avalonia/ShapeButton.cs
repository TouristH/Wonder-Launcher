// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Rendering;
using ShapePath = Avalonia.Controls.Shapes.Path;

namespace Wonder.UI.Avalonia;

/// <summary>A button drawn and hit-tested with the same geometry in local DIP coordinates.</summary>
public sealed class ShapeButton : Button, ICustomHitTest
{
    private readonly Geometry _geometry;
    private ShapePath? _surface;
    private ClickRipple? _ripple;
    private Point? _clickPosition;
    private bool _selected;

    public ShapeButton(MotionClock clock, Geometry geometry, Size size, Control content)
    {
        ArgumentNullException.ThrowIfNull(geometry);
        ArgumentNullException.ThrowIfNull(clock);
        Content = content;
        Width = size.Width;
        Height = size.Height;
        Padding = new Thickness(0);
        FocusAdorner = null;
        _geometry = geometry;

        Template = new FuncControlTemplate<ShapeButton>((_, _) =>
        {
            _surface = new ShapePath { Data = geometry };
            _ripple = new ClickRipple(clock, geometry);
            var reflection = new GlassSurface(this, clock, geometry);
            var presenter = new ContentPresenter
            {
                Clip = geometry,
                HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch,
                [!ContentPresenter.ContentProperty] = new TemplateBinding(ContentProperty)
            };
            UpdateHighlight();
            return new Grid { IsHitTestVisible = false, Children = { _surface, reflection, _ripple, presenter } };
        });
        ResourcesChanged += (_, _) => UpdateHighlight();
    }

    public void SetSelected(bool selected)
    {
        _selected = selected;
        UpdateHighlight();
    }

    public bool ContainsLocal(Point point) => _geometry.FillContains(point);

    // Avalonia 12's compositor transforms the point into this visual's coordinates before this call.
    bool ICustomHitTest.HitTest(Point point) => ContainsLocal(point);

    protected override void OnPointerPressed(PointerPressedEventArgs e)
    {
        _clickPosition = e.GetPosition(this);
        try { base.OnPointerPressed(e); }
        finally { _clickPosition = null; }
    }

    protected override void OnPointerReleased(PointerReleasedEventArgs e)
    {
        _clickPosition = e.GetPosition(this);
        try { base.OnPointerReleased(e); }
        finally { _clickPosition = null; }
    }

    protected override void OnClick()
    {
        // Only a completed click reaches here; captured drags and cancelled presses do not.
        _ripple?.Start(_clickPosition ?? new Point(Bounds.Width / 2, Bounds.Height / 2));
        base.OnClick();
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == IsPointerOverProperty || change.Property == IsPressedProperty || change.Property == IsFocusedProperty)
            UpdateHighlight();
    }

    private void UpdateHighlight()
    {
        if (_surface is null || WonderThemeResources.Find(this) is not { } theme) return;
        var emphasized = _selected || IsPressed || IsFocused;
        _surface.Fill = IsPressed || _selected ? theme.Pressed : IsPointerOver || IsFocused ? theme.Hover : theme.Materials.GlassFace;
        _surface.Stroke = emphasized ? theme.Materials.ActiveGlassRim : IsPointerOver ? theme.Materials.HoverRim : theme.Materials.GlassRim;
        _surface.StrokeThickness = emphasized ? 2.6 : IsPointerOver ? 1.8 : 1.2;
    }
}
