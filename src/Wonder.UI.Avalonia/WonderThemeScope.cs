// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.VisualTree;

namespace Wonder.UI.Avalonia;

/// <summary>Overrides theme inputs for one subtree. Nested scopes inherit the nearest
/// installed Wonder palette. RequestedThemeVariant controls the Fluent and Wonder light/dark variants together.</summary>
public sealed class WonderThemeScope : ThemeVariantScope
{
    public static readonly StyledProperty<Color?> AccentOverrideProperty =
        AvaloniaProperty.Register<WonderThemeScope, Color?>(nameof(AccentOverride));
    public static readonly StyledProperty<bool?> GlassOverrideProperty =
        AvaloniaProperty.Register<WonderThemeScope, bool?>(nameof(GlassOverride));
    private IResourceHost? _parentHost;
    private WonderThemeResources? _parentTheme;
    public WonderThemeResources Palette { get; } = new();

    public Color? AccentOverride
    {
        get => GetValue(AccentOverrideProperty);
        set => SetValue(AccentOverrideProperty, value);
    }

    public bool? GlassOverride
    {
        get => GetValue(GlassOverrideProperty);
        set => SetValue(GlassOverrideProperty, value);
    }

    public WonderThemeScope() => Palette.Install(Resources);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _parentHost = this.GetVisualParent() as IResourceHost;
        if (_parentHost is not null) _parentHost.ResourcesChanged += ParentResourcesChanged;
        ResolveParent();
        Refresh();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_parentHost is not null) _parentHost.ResourcesChanged -= ParentResourcesChanged;
        _parentHost = null;
        if (_parentTheme is not null) _parentTheme.Changed -= Refresh;
        _parentTheme = null;
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == AccentOverrideProperty || change.Property == GlassOverrideProperty ||
            change.Property == ActualThemeVariantProperty)
            Refresh();
    }

    private void ParentResourcesChanged(object? sender, ResourcesChangedEventArgs e)
    {
        if (ResolveParent()) Refresh();
    }

    private bool ResolveParent()
    {
        var theme = _parentHost is null ? null : WonderThemeResources.Find(_parentHost);
        if (ReferenceEquals(theme, _parentTheme)) return false;
        if (_parentTheme is not null) _parentTheme.Changed -= Refresh;
        _parentTheme = theme;
        if (theme is not null) theme.Changed += Refresh;
        return true;
    }

    private void Refresh()
    {
        Palette.Apply(ActualThemeVariant == ThemeVariant.Light,
            AccentOverride ?? _parentTheme?.LightAccent ?? WonderThemeResources.DefaultAccent,
            AccentOverride ?? _parentTheme?.DarkAccent ?? WonderThemeResources.DefaultAccent,
            GlassOverride ?? _parentTheme?.Materials.IsGlass ?? true);
    }
}
