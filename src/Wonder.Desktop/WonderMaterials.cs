// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Media;
using Wonder.UI.Avalonia;

namespace Wonder.Desktop;

internal static class WonderMaterials
{
    private static WonderSurfaceMaterials Materials => Palette.Root.Materials;
    public static LinearGradientBrush DesktopBackdrop => Materials.DesktopBackdrop;
    public static LinearGradientBrush MatteMetal => Materials.MatteMetal;
    public static LinearGradientBrush FrostedPanel => Materials.FrostedPanel;
    public static LinearGradientBrush FrostedCard => Materials.FrostedCard;
    public static LinearGradientBrush RaisedCard => Materials.RaisedCard;
    public static LinearGradientBrush GlassFace => Materials.GlassFace;
    public static LinearGradientBrush HoverFace => Materials.HoverFace;
    public static LinearGradientBrush GlassRim => Materials.GlassRim;
    public static LinearGradientBrush ActiveGlassRim => Materials.ActiveGlassRim;
    public static LinearGradientBrush HoverRim => Materials.HoverRim;
    public static RadialGradientBrush DiffusedLight => Materials.DiffusedLight;
    public static bool IsGlass => Materials.IsGlass;
    internal static event Action? StyleChanged
    {
        add => Materials.StyleChanged += value;
        remove => Materials.StyleChanged -= value;
    }
}
