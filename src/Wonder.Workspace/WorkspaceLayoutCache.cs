// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

namespace Wonder.Workspace;

/// <summary>Reuses the last partition geometry while its measurement inputs match.</summary>
public sealed class WorkspaceLayoutCache
{
    // The layout tree is mutable, including through plugin and importer paths.
    // Compare its measurement inputs in preorder so in-place edits are visible
    // before the next Arrange, without enumerating shortcuts or business data.
    private readonly List<NodeInputs> _nodes = [];
    private Viewport _viewport;
    private LayoutSnapshot? _snapshot;

    public LayoutSnapshot Measure(WorkspaceDocument document, double width, double height,
        string? expandedSidebarId = null, double? expandedSidebarExtent = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        var viewport = new Viewport(width, height, expandedSidebarId, expandedSidebarExtent);
        var index = 0;
        if (_snapshot is not null && viewport == _viewport && Matches(document.Root, ref index) && index == _nodes.Count)
            return _snapshot;

        var next = WorkspaceLayout.Measure(document, width, height, expandedSidebarId: expandedSidebarId,
            expandedSidebarExtent: expandedSidebarExtent);
        _nodes.Clear();
        Record(document.Root);
        _viewport = viewport;
        return _snapshot = next;
    }

    private bool Matches(LayoutNode? node, ref int index)
    {
        if (node is null) return true;
        if (index >= _nodes.Count || NodeInputs.From(node) != _nodes[index++]) return false;
        return node.Area is not null || Matches(node.First, ref index) && Matches(node.Second, ref index);
    }

    private void Record(LayoutNode? node)
    {
        if (node is null) return;
        _nodes.Add(NodeInputs.From(node));
        if (node.Area is not null) return;
        Record(node.First);
        Record(node.Second);
    }

    private readonly record struct Viewport(double Width, double Height, string? Expanded, double? Extent);
    private readonly record struct NodeInputs(string Id, bool Leaf, SplitAxis Axis, double Ratio, SidebarEdge Edge, double Extent)
    {
        internal static NodeInputs From(LayoutNode node) => node.Area is { } area
            ? new(area.Id, true, default, 0, area.SidebarEdge, area.SidebarExtent)
            : new(node.Id, false, node.Axis, node.Ratio, default, 0);
    }
}
