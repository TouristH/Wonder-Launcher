// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Wonder.Extensibility.Contracts;
using Avalonia.Controls;
using Avalonia;
using Avalonia.Media;
using Wonder.UI;
using Wonder.UI.Avalonia;
using Wonder.Workspace;

namespace Wonder.Desktop.Components;

// Native presentation remains a host detail. The public contracts project does not reference Avalonia.
internal sealed class ComponentRegistry
{
    private readonly Dictionary<string, ComponentRegistration> _registrations = new(StringComparer.Ordinal);
    public IReadOnlyList<ComponentDefinition> Definitions => _registrations.Values.Select(value => value.Definition).ToArray();

    public void Register(ComponentDefinition definition, Func<IComponentState, IComponentRuntime> runtime,
        Func<ComponentPresentationContext, ComponentContent> presentation, ComponentSidebarEntry? sidebarEntry = null,
        PluginBoardRegistration? board = null, WonderShape? shape = null)
    {
        ArgumentNullException.ThrowIfNull(definition);
        ArgumentNullException.ThrowIfNull(runtime);
        ArgumentNullException.ThrowIfNull(presentation);
        if (string.IsNullOrWhiteSpace(definition.Id) || definition.Id.Length > 160 ||
            !definition.Id.All(character => char.IsAsciiLetterOrDigit(character) || character is '.' or '_' or '-') ||
            string.IsNullOrWhiteSpace(definition.Title) ||
            !double.IsFinite(definition.Width) || !double.IsFinite(definition.Height) ||
            definition.Width is <= 0 or > 4096 || definition.Height is <= 0 or > 4096 ||
            definition.Outline is null || definition.Outline.Count is 1 or 2 ||
            definition.Outline.Any(point => !double.IsFinite(point.X) || !double.IsFinite(point.Y) ||
                point.X is < 0 or > 1 || point.Y is < 0 or > 1))
            throw new ArgumentException("组件定义的标识、尺寸或轮廓无效。", nameof(definition));
        definition = definition with { Outline = Array.AsReadOnly(definition.Outline.ToArray()) };
        var outline = shape is not null ? new ComponentOutline(shape) :
            definition.Outline.Count == 0 ? null : new ComponentOutline(new WonderShape.Polygon(
                definition.Outline.Select(point => new ShapePoint(point.X, point.Y))), clipContent: false);
        if (!_registrations.TryAdd(definition.Id, new(definition, runtime, presentation, sidebarEntry, board, outline)))
            throw new ArgumentException("组件定义已经注册。", nameof(definition));
    }

    public void RegisterVariant(string definitionId, ComponentVariant level, Size naturalSize,
        Func<ComponentPresentationContext, ComponentContent> presenter, bool useDefinitionOutline = false, WonderShape? shape = null)
    {
        var registration = Find(definitionId) ?? throw new ArgumentException("请先注册组件定义。", nameof(definitionId));
        ArgumentNullException.ThrowIfNull(presenter);
        if (!Enum.IsDefined(level) || level == ComponentVariant.Card ||
            level == ComponentVariant.Compact && registration.SidebarEntry is not null)
            throw new ArgumentException("组件形态无效或已由定义注册。", nameof(level));
        if (!double.IsFinite(naturalSize.Width) || !double.IsFinite(naturalSize.Height)
            || naturalSize.Width is <= 0 or > 4096 || naturalSize.Height is <= 0 or > 4096)
            throw new ArgumentOutOfRangeException(nameof(naturalSize));
        if (useDefinitionOutline && shape is not null)
            throw new ArgumentException("组件形态只能声明自己的轮廓或复用定义轮廓。", nameof(shape));
        var outline = useDefinitionOutline ? registration.Outline : shape is null ? null : new ComponentOutline(shape);
        if (!registration.Variants.TryAdd(level, new(naturalSize, presenter, outline)))
            throw new ArgumentException("此组件形态已经注册。", nameof(level));
    }

    public IReadOnlyList<ComponentVariant> SupportedVariants(string id)
    {
        var registration = Find(id);
        return registration is null ? [] : Enum.GetValues<ComponentVariant>().Where(registration.Supports).ToArray();
    }

    public ComponentVariantSelection ResolveVariant(string id, ComponentVariant? requested, bool sidebar)
    {
        var registration = Find(id);
        if (registration is null) return new(ComponentVariant.Card, VariantSelectionReason.MissingDefinition);
        var preferred = sidebar ? ComponentVariant.Compact : requested ?? ComponentVariant.Card;
        if (!registration.Supports(preferred))
            return new(ComponentVariant.Card, sidebar ? VariantSelectionReason.LegacySidebar : VariantSelectionReason.Unsupported);
        return new(preferred, sidebar ? VariantSelectionReason.Sidebar : VariantSelectionReason.Normal,
            preferred == ComponentVariant.Compact ? registration.CompactEntry : null);
    }

    internal ComponentRegistration? Find(string id) => _registrations.GetValueOrDefault(id);
    internal void Unregister(string id) => _registrations.Remove(id);
}

internal sealed record ComponentRegistration(ComponentDefinition Definition,
    Func<IComponentState, IComponentRuntime> CreateRuntime,
    Func<ComponentPresentationContext, ComponentContent> CreatePresentation,
    ComponentSidebarEntry? SidebarEntry, PluginBoardRegistration? Board, ComponentOutline? Outline)
{
    private static readonly ComponentSidebarEntry DefaultDetailsEntry = new();
    internal Dictionary<ComponentVariant, ComponentVariantPresentation> Variants { get; } = [];
    // Single-presentation registrations keep their original sidebar control. Variant-aware
    // registrations can always open their default presenter from a compact host entry.
    internal ComponentSidebarEntry? CompactEntry => SidebarEntry ??
        (Variants.Count > 0 && !Variants.ContainsKey(ComponentVariant.Compact) ? DefaultDetailsEntry : null);
    internal ComponentOutline? GetOutline(ComponentVariant variant) =>
        variant == ComponentVariant.Card ? Outline : Variants.GetValueOrDefault(variant)?.Outline;

    internal bool Supports(ComponentVariant variant) => variant == ComponentVariant.Card ||
        variant == ComponentVariant.Compact && CompactEntry is not null || Variants.ContainsKey(variant);
}

internal enum VariantSelectionReason { Normal, Sidebar, LegacySidebar, Unsupported, MissingDefinition }

internal readonly record struct ComponentVariantSelection(ComponentVariant Variant, VariantSelectionReason Reason,
    ComponentSidebarEntry? Entry = null);

internal sealed record ComponentVariantPresentation(Size NaturalSize,
    Func<ComponentPresentationContext, ComponentContent> Create, ComponentOutline? Outline);

internal sealed class ComponentOutline(WonderShape shape, bool clipContent = true)
{
    private Geometry? _geometry;
    internal Geometry Geometry => _geometry ??= WonderGeometry.Create(shape);
    // The original plugin polygon described hit testing. Its presenter still owns the visible rim.
    internal bool ClipContent { get; } = clipContent;
}

// Only native registrations opt in. A null action opens the component's full detail view.
internal sealed record ComponentSidebarEntry(string? ActionId = null, Action<Window?>? OpenPage = null, string? Title = null);
