// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Wonder.Desktop.Components;
using Wonder.Extensibility.Contracts;
using Wonder.Workspace;

namespace Wonder.Desktop;

public sealed partial class WorkspaceView
{
    internal void OpenPluginBoardArea(string definitionId, PluginBoardRegistration board)
    {
        if (_disposed || !board.OpensWorkspaceArea || !ReferenceEquals(Components.Registry.Find(definitionId)?.Board, board)) return;
        CancelGesture();
        var area = Document.AddPluginBoardArea(definitionId, board.Title);
        if (area is null) return;
        if (!_areas.TryGetValue(area.Id, out var view) || !ReferenceEquals(view.BoardRegistration, board))
        {
            CommitStructure();
            view = _areas[area.Id];
        }
        if (area.SidebarEdge != SidebarEdge.None) OpenSidebar(area.Id);
        if (view.BoardView is { IsKeyboardFocusWithin: false } stage) stage.Focus();
    }

    private void ClosePluginBoardArea(Area area)
    {
        if (_disposed || !Document.PausePluginBoardArea(area)) return;
        CommitStructure();
        Focus();
    }

    private PluginBoardRegistration? GetAreaBoard(Area area) => area.PluginBoardDefinitionId is { } id &&
        Components.Registry.Find(id)?.Board is { OpensWorkspaceArea: true } board ? board : null;

    // A layout rebuild can refresh shortcut presenters, but must not detach a live native viewport or restart a scene.
    private void KeepActiveBoardViews()
    {
        // Removing or moving the last shortcut in a paused board must reclaim its empty space.
        foreach (var area in Document.Areas.Where(area => area.PluginBoardPaused && area.Components.Count == 0).ToArray())
            Document.RemoveArea(area.Id);
        foreach (var view in _areas.Values.ToArray())
        {
            if (!view.Area.PluginBoardPaused && view.BoardRegistration is { } board &&
                ReferenceEquals(Document.FindArea(view.Area.Id), view.Area) &&
                ReferenceEquals(GetAreaBoard(view.Area), board)) continue;
            view.Dispose();
            _areas.Remove(view.Area.Id);
        }
        if (_areas.Count == 0)
        {
            Children.Clear();
            return;
        }
        for (var i = Children.Count - 1; i >= 0; i--)
            if (Children[i] is not AreaView view || !_areas.ContainsKey(view.Area.Id)) Children.RemoveAt(i);
    }
}
