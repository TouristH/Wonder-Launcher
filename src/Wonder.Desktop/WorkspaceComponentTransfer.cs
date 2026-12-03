// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Input;
using Wonder.Workspace;

namespace Wonder.Desktop;

// A grab stays at the same native DIP within a presentation. When its variant changes,
// the source footprint locates the corresponding point in the new presentation.
internal readonly record struct ComponentGrabAnchor(ComponentVariant Variant, Vector Offset, Size SourceSize)
{
    public static ComponentGrabAnchor At(ComponentVariant variant, Point pointer, Rect displayed, Size native)
    {
        if (displayed.Width <= 0 || displayed.Height <= 0) return default;
        var offset = displayed.Center - pointer;
        return new(variant, new Vector(offset.X * native.Width / displayed.Width,
            offset.Y * native.Height / displayed.Height), native);
    }

    public Vector OffsetFor(ComponentVariant target, Size displayed, double scale) =>
        target == Variant || SourceSize.Width <= 0 || SourceSize.Height <= 0
            ? Offset * scale
            : new Vector(Offset.X * displayed.Width / SourceSize.Width, Offset.Y * displayed.Height / SourceSize.Height);
}

internal sealed record WorkspaceComponentTransfer(WorkspaceView Source, ComponentItem Shortcut, ComponentGrabAnchor Anchor = default, bool UsesFloatingPreview = false)
{
    public WorkspaceDocument Document { get; } = Source.Document;
    public static readonly DataFormat<WorkspaceComponentTransfer> Format =
        DataFormat.CreateInProcessFormat<WorkspaceComponentTransfer>("Wonder.WorkspaceShortcut");
}
