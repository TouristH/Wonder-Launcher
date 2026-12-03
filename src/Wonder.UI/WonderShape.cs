// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

namespace Wonder.UI;

/// <summary>A closed shape in the unit square. A presentation scales each axis to its own size.</summary>
public abstract class WonderShape
{
    private WonderShape() { }

    public static WonderShape Box { get; } = new BoxShape();
    public static WonderShape Ellipse { get; } = new EllipseShape();
    private sealed class BoxShape : WonderShape;
    private sealed class EllipseShape : WonderShape;

    public sealed class RoundedBox : WonderShape
    {
        public double RadiusX { get; }
        public double RadiusY { get; }

        public RoundedBox(double radiusX, double radiusY)
        {
            if (!double.IsFinite(radiusX) || radiusX is < 0 or > .5) throw new ArgumentOutOfRangeException(nameof(radiusX));
            if (!double.IsFinite(radiusY) || radiusY is < 0 or > .5) throw new ArgumentOutOfRangeException(nameof(radiusY));
            RadiusX = radiusX;
            RadiusY = radiusY;
        }
    }

    public sealed class Polygon : WonderShape
    {
        public IReadOnlyList<ShapePoint> Points { get; }

        public Polygon(IEnumerable<ShapePoint> points)
        {
            ArgumentNullException.ThrowIfNull(points);
            Points = Array.AsReadOnly(points.ToArray());
            if (Points.Count < 3) throw new ArgumentException("A polygon requires at least three points.", nameof(points));
        }
    }

    public static Polygon RegularPolygon(int sides, double rotationDegrees = -90, double radius = .5)
    {
        if (sides is < 3 or > 64) throw new ArgumentOutOfRangeException(nameof(sides));
        if (!double.IsFinite(rotationDegrees)) throw new ArgumentOutOfRangeException(nameof(rotationDegrees));
        if (!double.IsFinite(radius) || radius is <= 0 or > .5) throw new ArgumentOutOfRangeException(nameof(radius));
        var rotation = Math.IEEERemainder(rotationDegrees, 360) * Math.PI / 180;
        return new Polygon(Enumerable.Range(0, sides).Select(index =>
        {
            var angle = rotation + Math.PI * 2 * index / sides;
            return new ShapePoint(.5 + Math.Cos(angle) * radius, .5 + Math.Sin(angle) * radius);
        }));
    }

    /// <summary>Closed line and cubic Bézier contours with an explicit interior fill rule.</summary>
    public sealed class VectorPath : WonderShape
    {
        public IReadOnlyList<ShapeContour> Contours { get; }
        public ShapeFillRule FillRule { get; }

        public VectorPath(IEnumerable<ShapeContour> contours, ShapeFillRule fillRule = ShapeFillRule.EvenOdd)
        {
            ArgumentNullException.ThrowIfNull(contours);
            if (!Enum.IsDefined(fillRule)) throw new ArgumentOutOfRangeException(nameof(fillRule));
            Contours = Array.AsReadOnly(contours.ToArray());
            if (Contours.Count == 0 || Contours.Any(contour => contour is null))
                throw new ArgumentException("A vector path requires valid contours.", nameof(contours));
            FillRule = fillRule;
        }
    }
}

public enum ShapeFillRule { EvenOdd, NonZero }

public readonly record struct ShapePoint
{
    public double X { get; }
    public double Y { get; }
    public ShapePoint(double x, double y)
    {
        if (!double.IsFinite(x) || x is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(x));
        if (!double.IsFinite(y) || y is < 0 or > 1) throw new ArgumentOutOfRangeException(nameof(y));
        X = x;
        Y = y;
    }
}

public sealed class ShapeContour
{
    public ShapePoint Start { get; }
    public IReadOnlyList<ShapeSegment> Segments { get; }

    public ShapeContour(ShapePoint start, IEnumerable<ShapeSegment> segments)
    {
        ArgumentNullException.ThrowIfNull(segments);
        Start = start;
        Segments = Array.AsReadOnly(segments.ToArray());
        if (Segments.Count == 0) throw new ArgumentException("A contour requires at least one segment.", nameof(segments));
    }
}

public readonly record struct ShapeSegment
{
    public ShapePoint End { get; }
    public ShapePoint? FirstControl { get; }
    public ShapePoint? SecondControl { get; }

    private ShapeSegment(ShapePoint end, ShapePoint? firstControl, ShapePoint? secondControl) =>
        (End, FirstControl, SecondControl) = (end, firstControl, secondControl);

    public static ShapeSegment LineTo(ShapePoint end) => new(end, null, null);
    public static ShapeSegment CubicTo(ShapePoint firstControl, ShapePoint secondControl, ShapePoint end) =>
        new(end, firstControl, secondControl);
}
