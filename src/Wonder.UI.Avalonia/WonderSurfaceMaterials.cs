// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Media;
using Avalonia.Controls;

namespace Wonder.UI.Avalonia;

/// <summary>Shared material brushes stay attached to their surfaces across live theme changes.</summary>
public sealed class WonderSurfaceMaterials
{
    public const string CardKey = "Wonder.FrostedCard", RimKey = "Wonder.GlassRim";
    public readonly LinearGradientBrush DesktopBackdrop = new();
    public readonly LinearGradientBrush MatteMetal = new();
    public readonly LinearGradientBrush FrostedPanel = new();
    public readonly LinearGradientBrush FrostedCard = new();
    public readonly LinearGradientBrush RaisedCard = new();
    public readonly LinearGradientBrush GlassFace = new();
    public readonly LinearGradientBrush HoverFace = new();
    public readonly LinearGradientBrush GlassRim = new();
    public readonly LinearGradientBrush ActiveGlassRim = new();
    public readonly LinearGradientBrush HoverRim = new();
    public readonly RadialGradientBrush DiffusedLight = new();

    public bool IsGlass { get; private set; } = true;
    public event Action? StyleChanged;

    private readonly WonderThemeResources palette;
    internal WonderSurfaceMaterials(WonderThemeResources palette) => this.palette = palette;

    internal void Install(IResourceDictionary resources)
    {
        resources["Wonder.DesktopBackdrop"] = DesktopBackdrop;
        resources["Wonder.MatteMetal"] = MatteMetal;
        resources["Wonder.FrostedPanel"] = FrostedPanel;
        resources[CardKey] = FrostedCard;
        resources["Wonder.RaisedCard"] = RaisedCard;
        resources["Wonder.GlassFace"] = GlassFace;
        resources["Wonder.HoverFace"] = HoverFace;
        resources[RimKey] = GlassRim;
        resources["Wonder.ActiveGlassRim"] = ActiveGlassRim;
        resources["Wonder.HoverRim"] = HoverRim;
        resources["Wonder.DiffusedLight"] = DiffusedLight;
    }

    internal void Apply(bool light, bool glass)
    {
        var wasGlass = IsGlass;
        IsGlass = glass;
        var capabilities = glass
            ? MaterialCapabilities.LinearGradient | MaterialCapabilities.RadialGradient
            : MaterialCapabilities.None;
        var recipes = WonderMaterialRecipes.ForTheme(light);
        ApplyMaterial(recipes.DesktopBackdrop, capabilities, DesktopBackdrop, overlay: DiffusedLight);
        ApplyMaterial(recipes.MatteMetal, capabilities, MatteMetal);
        ApplyMaterial(recipes.FrostedPanel, capabilities, FrostedPanel);
        ApplyMaterial(recipes.FrostedCard, capabilities, FrostedCard, GlassRim);
        // Both cards use the same rim resource, already updated above.
        ApplyMaterial(recipes.RaisedCard, capabilities, RaisedCard);
        ApplyMaterial(recipes.ActiveFace, capabilities, GlassFace, ActiveGlassRim);
        ApplyMaterial(recipes.HoverFace, capabilities, HoverFace, HoverRim);
        if (wasGlass != IsGlass) StyleChanged?.Invoke();
    }

    private void ApplyMaterial(MaterialDescriptor recipe, MaterialCapabilities capabilities, LinearGradientBrush fill,
        LinearGradientBrush? edge = null, RadialGradientBrush? overlay = null)
    {
        var showOverlay = false;
        foreach (var (role, paint) in recipe.Resolve(capabilities))
        {
            switch (role)
            {
                case MaterialLayerRole.Fill:
                    MaterialBrushRenderer.Apply(fill, paint, palette);
                    break;
                case MaterialLayerRole.Edge when edge is not null:
                    MaterialBrushRenderer.Apply(edge, paint, palette);
                    break;
                case MaterialLayerRole.Overlay when overlay is not null:
                    MaterialBrushRenderer.Apply(overlay, paint, palette);
                    showOverlay = true;
                    break;
            }
        }
        if (overlay is not null) overlay.Opacity = showOverlay ? 1 : 0;
    }
}
