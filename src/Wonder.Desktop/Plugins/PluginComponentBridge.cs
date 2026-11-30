// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia.Threading;
using Wonder.Extensibility;
using Wonder.Extensibility.Contracts;

namespace Wonder.Desktop.Components;

/// <summary>Adapts activation-owned, framework-independent contributions to the desktop.</summary>
internal sealed class PluginComponentBridge(WorkspaceView workspace)
{
    private readonly Dictionary<string, PluginComponentRegistration> _current = new(StringComparer.Ordinal);

    internal bool Synchronize(IReadOnlyList<PluginComponentRegistration> contributions,
        IReadOnlyList<InstalledPlugin>? installedPlugins = null)
    {
        Dispatcher.UIThread.VerifyAccess();
        var next = contributions.ToDictionary(item => item.Definition.Id, StringComparer.Ordinal);
        var changed = _current.Keys.Union(next.Keys).Where(id =>
            !_current.TryGetValue(id, out var previous) || !next.TryGetValue(id, out var replacement) ||
            !ReferenceEquals(previous, replacement)).ToHashSet(StringComparer.Ordinal);
        var removed = _current.Keys.Except(next.Keys).ToHashSet(StringComparer.Ordinal);
        // Older layouts can still contain cards from plugins disabled before this session.
        // Use the most specific installed owner; unrelated missing definitions retain their placeholders.
        if (installedPlugins is not null)
        {
            var owners = installedPlugins.OrderByDescending(plugin => plugin.Manifest.Id.Length).ToArray();
            foreach (var id in workspace.Document.Library.Select(item => item.DefinitionId)
                         .Concat(workspace.Document.Areas.Select(area => area.PluginBoardDefinitionId).OfType<string>()).Distinct())
            {
                if (next.ContainsKey(id) || workspace.Components.Registry.Find(id) is not null) continue;
                var owner = owners.FirstOrDefault(plugin => id.StartsWith(plugin.Manifest.Id + ".", StringComparison.Ordinal));
                if (owner is { Enabled: false, Error: null }) removed.Add(id);
            }
        }
        changed.UnionWith(removed);
        if (changed.Count == 0) return false;
        foreach (var id in changed)
        {
            if (_current.Remove(id)) workspace.Components.Registry.Unregister(id);
            if (!next.TryGetValue(id, out var registration)) continue;
            workspace.Components.Registry.Register(registration.Definition, registration.CreateRuntime,
                context => PluginCardPresenter.Present(registration.Card, context, registration.Board, workspace.OpenPluginBoardArea),
                board: registration.Board);
            _current.Add(id, registration);
        }
        workspace.RefreshPluginComponents(changed, removed);
        return true;
    }
}
