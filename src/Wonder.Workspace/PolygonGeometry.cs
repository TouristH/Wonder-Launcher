// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

namespace Wonder.Workspace;

public readonly record struct PolygonPoint(double X, double Y);

public static class PolygonGeometry
{
    /// <summary>Creates a regular polygon in normalized coordinates centered at (0.5, 0.5).</summary>
    public static IReadOnlyList<PolygonPoint> RegularPolygon(int sides, double rotationDegrees = -90, double radius = .5)
        => Array.AsReadOnly(UI.WonderShape.RegularPolygon(sides, rotationDegrees, radius).Points
            .Select(point => new PolygonPoint(point.X, point.Y)).ToArray());

    public static IReadOnlyList<PolygonPoint> Diamond() => RegularPolygon(4);
}
