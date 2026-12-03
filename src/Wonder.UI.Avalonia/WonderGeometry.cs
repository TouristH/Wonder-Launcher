// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Media;

namespace Wonder.UI.Avalonia;

public static class WonderGeometry
{
    public static Geometry Create(WonderShape shape)
    {
        ArgumentNullException.ThrowIfNull(shape);
        var unit = new Rect(0, 0, 1, 1);
        if (shape == WonderShape.Box) return new RectangleGeometry(unit);
        if (shape == WonderShape.Ellipse) return new EllipseGeometry(unit);
        return shape switch
        {
            WonderShape.RoundedBox rounded => new RectangleGeometry(unit, rounded.RadiusX, rounded.RadiusY),
            WonderShape.Polygon polygon => Polygon(polygon.Points.Select(ToPoint).ToArray()),
            WonderShape.VectorPath path => CreatePath(path),
            _ => throw new ArgumentOutOfRangeException(nameof(shape))
        };
    }

    public static Geometry AtSize(Geometry normalized, Size size)
    {
        var scaled = normalized.Clone();
        scaled.Transform = new ScaleTransform(size.Width, size.Height);
        return scaled;
    }

    private static Point ToPoint(ShapePoint point) => new(point.X, point.Y);

    private static StreamGeometry CreatePath(WonderShape.VectorPath path)
    {
        var geometry = new StreamGeometry();
        using var context = geometry.Open();
        context.SetFillRule(path.FillRule == ShapeFillRule.EvenOdd ? FillRule.EvenOdd : FillRule.NonZero);
        foreach (var contour in path.Contours)
        {
            context.BeginFigure(ToPoint(contour.Start), true);
            foreach (var segment in contour.Segments)
            {
                if (segment.FirstControl is { } first && segment.SecondControl is { } second)
                    context.CubicBezierTo(ToPoint(first), ToPoint(second), ToPoint(segment.End));
                else context.LineTo(ToPoint(segment.End));
            }
            context.EndFigure(true);
        }
        return geometry;
    }

    public static StreamGeometry Polygon(IReadOnlyList<Point> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (points.Count < 3) throw new ArgumentException("A polygon requires at least three points.", nameof(points));
        var shape = new StreamGeometry();
        using var context = shape.Open();
        context.BeginFigure(points[0], true);
        for (var i = 1; i < points.Count; i++) context.LineTo(points[i]);
        context.EndFigure(true);
        return shape;
    }
}
