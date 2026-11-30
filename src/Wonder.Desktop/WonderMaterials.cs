// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Media;
using Wonder.Workspace;

namespace Wonder.Desktop;

/// <summary>Shared material brushes stay attached to their surfaces across live theme changes.</summary>
internal static class WonderMaterials
{
    private static readonly RelativePoint TopLeft = new(0, 0, RelativeUnit.Relative);
    private static readonly RelativePoint BottomRight = new(1, 1, RelativeUnit.Relative);
    public static readonly LinearGradientBrush DesktopBackdrop = Linear(TopLeft, BottomRight, 0, .48, 1);
    public static readonly LinearGradientBrush MatteMetal = Linear(TopLeft, new(0, 1, RelativeUnit.Relative), 0, .06, .52, 1);
    public static readonly LinearGradientBrush FrostedPanel = Linear(TopLeft, BottomRight, 0, .45, 1);
    public static readonly LinearGradientBrush FrostedCard = Linear(TopLeft, BottomRight, 0, .5, 1);
    public static readonly LinearGradientBrush RaisedCard = Linear(TopLeft, BottomRight, 0, .5, 1);
    public static readonly LinearGradientBrush GlassFace = Linear(TopLeft, BottomRight, 0, .3, .66, 1);
    public static readonly LinearGradientBrush HoverFace = Linear(TopLeft, BottomRight, 0, .3, .66, 1);
    public static readonly LinearGradientBrush GlassRim = Linear(TopLeft, BottomRight, 0, .32, .7, 1);
    public static readonly LinearGradientBrush ActiveGlassRim = Linear(TopLeft, BottomRight, 0, .33, .7, 1);
    public static readonly LinearGradientBrush HoverRim = Linear(TopLeft, BottomRight, 0, .33, .7, 1);
    // One off-centre band of diffused light remains continuous under every translucent panel.
    // Its edges are painted by the gradient, so resizing never needs a blurred render target.
    public static readonly RadialGradientBrush DiffusedLight = new()
    {
        Center = new RelativePoint(.21, -.90, RelativeUnit.Relative),
        GradientOrigin = new RelativePoint(.21, -.90, RelativeUnit.Relative),
        RadiusX = new RelativeScalar(1.25, RelativeUnit.Relative),
        RadiusY = new RelativeScalar(2.05, RelativeUnit.Relative),
        GradientStops = Stops(0, .68, .75, .80, .845, .90, 1)
    };

    public static bool IsGlass { get; private set; } = true;
    internal static event Action? StyleChanged;

    static WonderMaterials() => Apply(false, InterfaceStyle.FrostedGlass);

    private static LinearGradientBrush Linear(RelativePoint start, RelativePoint end, params double[] offsets)
        => new() { StartPoint = start, EndPoint = end, GradientStops = Stops(offsets) };

    private static GradientStops Stops(params double[] offsets)
    {
        var stops = new GradientStops();
        foreach (var offset in offsets) stops.Add(new GradientStop(Colors.Transparent, offset));
        return stops;
    }

    private static void Paint(GradientBrush brush, params Color[] colors)
    {
        for (var i = 0; i < colors.Length; i++) brush.GradientStops[i].Color = colors[i];
    }

    private static void Solid(GradientBrush brush, Color color)
    {
        foreach (var stop in brush.GradientStops) stop.Color = color;
    }

    internal static void Apply(bool light, InterfaceStyle style)
    {
        var wasGlass = IsGlass;
        IsGlass = style == InterfaceStyle.FrostedGlass;
        DiffusedLight.Opacity = IsGlass ? 1 : 0;
        if (IsGlass) PaintGlass(light);
        else
        {
            // Keep the brush instances already held by controls while restoring their original flat fills.
            Solid(DesktopBackdrop, Palette.Background.Color);
            Solid(MatteMetal, Palette.Header.Color);
            Solid(FrostedPanel, Palette.Surface.Color);
            Solid(FrostedCard, Palette.Surface.Color);
            Solid(RaisedCard, Palette.Raised.Color);
            Solid(GlassFace, Palette.Active.Color);
            Solid(HoverFace, Palette.Hover.Color);
            Solid(GlassRim, Palette.Line.Color);
            Solid(ActiveGlassRim, Palette.Emphasis.Color);
            Solid(HoverRim, Palette.LineStrong.Color);
        }
        if (wasGlass != IsGlass) StyleChanged?.Invoke();
    }

    private static void PaintGlass(bool light)
    {
        var accent = Palette.Accent.Color;
        var surface = Palette.Surface.Color;
        var metal = Palette.Header.Color;
        var baseColor = Palette.Background.Color;
        var steel = Color.FromRgb(113, 141, 174);
        var silver = Color.FromRgb(226, 237, 245);
        var frost = Palette.Blend(surface, silver, light ? .22 : .10);
        Paint(DesktopBackdrop, Palette.Blend(baseColor, accent, light ? .24 : .27),
            Palette.Blend(baseColor, steel, .12), Palette.Blend(baseColor, steel, light ? .39 : .37));
        Paint(MatteMetal, Palette.Blend(metal, steel, light ? .29 : .42),
            Palette.Blend(metal, silver, light ? .47 : .16), Palette.Blend(metal, steel, .13), metal);
        Paint(FrostedPanel, frost.WithAlpha(211), surface.WithAlpha((byte)(light ? 174 : 166)),
            Palette.Blend(surface, steel, .08).WithAlpha(155));
        foreach (var brush in new[] { FrostedCard, RaisedCard })
            Paint(brush, Palette.Blend(frost, accent, light ? .035 : .055).WithAlpha(250),
                surface.WithAlpha(240), Palette.Blend(surface, steel, light ? .12 : .065).WithAlpha(244));
        foreach (var brush in new[] { GlassFace, HoverFace })
            Paint(brush, Palette.Blend(surface, accent, light ? .17 : .30),
                Palette.Blend(surface, accent, light ? .07 : .16), Palette.Blend(surface, accent, .09),
                Palette.Blend(surface, steel, light ? .17 : .22));
        Paint(GlassRim, light ? Colors.White : Palette.Blend(surface, silver, .41),
            Palette.Blend(surface, steel, light ? .37 : .22), Palette.Blend(baseColor, steel, .24),
            Palette.Blend(surface, silver, light ? .64 : .33));
        foreach (var brush in new[] { ActiveGlassRim, HoverRim })
            Paint(brush, Palette.Blend(accent, light ? metal : Colors.White, light ? .23 : .65),
                accent, Palette.Blend(accent, steel, .46), Palette.Blend(accent, light ? metal : Colors.White, .22));
        var glow = Palette.Blend(accent, silver, light ? .04 : .12);
        Paint(DiffusedLight, glow.WithAlpha(0), glow.WithAlpha(0), glow.WithAlpha(12),
            glow.WithAlpha(50), glow.WithAlpha((byte)(light ? 76 : 89)), glow.WithAlpha(44), glow.WithAlpha(0));
    }

    private static Color WithAlpha(this Color color, byte alpha) => Color.FromArgb(alpha, color.R, color.G, color.B);
}
