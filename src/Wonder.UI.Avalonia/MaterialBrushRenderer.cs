// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Collections.Immutable;
using Avalonia;
using Avalonia.Media;

namespace Wonder.UI.Avalonia;

internal static class MaterialBrushRenderer
{
    private static readonly Color Silver = Color.FromRgb(226, 237, 245);
    // Controls hold these brushes across updates. A flat fallback can recolour the existing
    // gradient stops, and a subsequent gradient can reuse those same stops.
    internal static void Apply(GradientBrush brush, MaterialPaint paint, WonderThemeResources palette)
    {
        switch (paint)
        {
            case MaterialPaint.Solid solid:
                var color = ColorOf(solid.Tint, palette);
                if (brush.GradientStops.Count == 0)
                {
                    brush.GradientStops.Add(new GradientStop(color, 0));
                    brush.GradientStops.Add(new GradientStop(color, 1));
                }
                foreach (var stop in brush.GradientStops) stop.Color = color;
                break;
            case MaterialPaint.Linear linear when brush is LinearGradientBrush line:
                line.StartPoint = Relative(linear.Start);
                line.EndPoint = Relative(linear.End);
                ApplyStops(line.GradientStops, linear.Stops, palette);
                break;
            case MaterialPaint.Radial radial when brush is RadialGradientBrush glow:
                glow.Center = glow.GradientOrigin = Relative(radial.Center);
                glow.RadiusX = new RelativeScalar(radial.RadiusX, RelativeUnit.Relative);
                glow.RadiusY = new RelativeScalar(radial.RadiusY, RelativeUnit.Relative);
                ApplyStops(glow.GradientStops, radial.Stops, palette);
                break;
            default:
                throw new ArgumentException("The brush cannot render this material paint.", nameof(brush));
        }
    }

    private static RelativePoint Relative(MaterialPoint point) => new(point.X, point.Y, RelativeUnit.Relative);

    private static void ApplyStops(GradientStops target, ImmutableArray<MaterialStop> source, WonderThemeResources palette)
    {
        for (var i = 0; i < source.Length; i++)
        {
            var stop = source[i];
            var color = ColorOf(stop.Tint, palette);
            if (i == target.Count) target.Add(new GradientStop(color, stop.Offset));
            else
            {
                target[i].Offset = stop.Offset;
                target[i].Color = color;
            }
        }
        while (target.Count > source.Length) target.RemoveAt(target.Count - 1);
    }

    private static Color ColorOf(MaterialTint tint, WonderThemeResources palette)
    {
        var color = Resolve(tint.Source);
        if (tint.Mix is { } mix) color = WonderThemeResources.Blend(color, Resolve(mix), tint.Amount);
        return tint.Alpha is { } alpha ? Color.FromArgb(alpha, color.R, color.G, color.B) : color;

        Color Resolve(MaterialTone tone) => tone switch
        {
            MaterialTone.Background => palette.Background.Color,
            MaterialTone.Surface => palette.Surface.Color,
            MaterialTone.Header => palette.Header.Color,
            MaterialTone.Raised => palette.Raised.Color,
            MaterialTone.Active => palette.Active.Color,
            MaterialTone.Hover => palette.Hover.Color,
            MaterialTone.Line => palette.Line.Color,
            MaterialTone.LineStrong => palette.LineStrong.Color,
            MaterialTone.Emphasis => palette.Emphasis.Color,
            MaterialTone.Accent => palette.Accent.Color,
            MaterialTone.Steel => Color.FromRgb(113, 141, 174),
            MaterialTone.Silver => Silver,
            MaterialTone.White => Colors.White,
            MaterialTone.Frost => WonderThemeResources.Blend(palette.Surface.Color, Silver, palette.IsLight ? .22 : .10),
            _ => throw new ArgumentOutOfRangeException(nameof(tone))
        };
    }
}
