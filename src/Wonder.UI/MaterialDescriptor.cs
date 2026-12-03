// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Collections.Immutable;

namespace Wonder.UI;

[Flags]
public enum MaterialCapabilities { None = 0, LinearGradient = 1, RadialGradient = 2 }

public enum MaterialLayerRole { Fill, Edge, Overlay }
public enum MaterialTone
{
    Background, Surface, Header, Raised, Active, Hover, Line, LineStrong, Emphasis, Accent,
    Steel, Silver, White, Frost
}

public readonly record struct MaterialTint(MaterialTone Source, MaterialTone? Mix = null, double Amount = 0, byte? Alpha = null);
public readonly record struct MaterialPoint(double X, double Y);
public readonly record struct MaterialStop(double Offset, MaterialTint Tint);

/// <summary>Gradient geometry is relative to the surface receiving this layer.</summary>
public abstract record MaterialPaint
{
    private MaterialPaint() { }
    public abstract MaterialCapabilities Requires { get; }

    public sealed record Solid(MaterialTint Tint) : MaterialPaint
    {
        public override MaterialCapabilities Requires => MaterialCapabilities.None;
    }

    public sealed record Linear(MaterialPoint Start, MaterialPoint End, ImmutableArray<MaterialStop> Stops) : MaterialPaint
    {
        public override MaterialCapabilities Requires => MaterialCapabilities.LinearGradient;
    }

    public sealed record Radial(MaterialPoint Center, double RadiusX, double RadiusY, ImmutableArray<MaterialStop> Stops) : MaterialPaint
    {
        public override MaterialCapabilities Requires => MaterialCapabilities.RadialGradient;
    }
}

/// <summary>An unsupported layer uses its solid fallback. A layer without a fallback is optional.</summary>
public sealed record MaterialLayer(MaterialLayerRole Role, MaterialPaint Paint, MaterialPaint.Solid? Fallback = null);

public sealed record MaterialDescriptor(ImmutableArray<MaterialLayer> Layers)
{
    /// <summary>Yields supported paints and fallbacks in back-to-front drawing order.</summary>
    public IEnumerable<(MaterialLayerRole Role, MaterialPaint Paint)> Resolve(MaterialCapabilities capabilities)
    {
        foreach (var layer in Layers)
        {
            if ((capabilities & layer.Paint.Requires) == layer.Paint.Requires)
                yield return (layer.Role, layer.Paint);
            else if (layer.Fallback is { } fallback)
                yield return (layer.Role, fallback);
        }
    }
}
