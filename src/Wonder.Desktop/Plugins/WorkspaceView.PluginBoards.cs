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
        if (view.BoardView is { } stage)
        {
            view.SelectPanel(null);
            if (!stage.IsEffectivelyVisible) UpdateLayout();
            if (!stage.IsKeyboardFocusWithin) stage.Focus();
        }
    }

    private void ClosePluginBoardArea(Area area)
    {
        if (_disposed || !Document.PausePluginBoardArea(area)) return;
        CommitStructure();
        Focus();
    }

    private PluginBoardRegistration? GetAreaBoard(Area area) => area.PluginBoardDefinitionId is { } id &&
        Components.Registry.Find(id)?.Board is { OpensWorkspaceArea: true } board ? board : null;

}
