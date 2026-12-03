// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Wonder.Core;

namespace Wonder.Application;

public sealed partial class InstanceService
{
    public Task<string?> UntrackInstanceAsync(string id) => CommitAsync(catalog => UntrackInstance(catalog, id));

    private void UntrackInstance(InstanceCatalog catalog, string id)
    {
        var item = Require(catalog, id);
        if (_launchId == id) throw new InvalidOperationException("实例正在启动或运行，暂不能移除登记。");
        if (!catalog.UntrackedInstances.Any(entry => MatchesUntracked(entry, item)))
            catalog.UntrackedInstances.Add(new(Full(item.SourcePath), TrackingKey(item)));
        catalog.Instances.Remove(item);
        if (catalog.SelectedInstanceId == id) catalog.SelectedInstanceId = catalog.Instances.FirstOrDefault()?.Id;
    }

    public Task<string?> StopTrackingDirectoryAsync(string path) => CommitAsync(catalog =>
    {
        var root = Full(path);
        if (!catalog.GameDirectories.Any(existing => Same(existing, root))) throw new InvalidOperationException("游戏目录未登记。");
        if (catalog.Instances.Any(item => item.Id == _launchId && InTrackingRoot(item, root)))
            throw new InvalidOperationException("此目录中的实例正在启动或运行，暂不能停止跟踪。");
        catalog.GameDirectories.RemoveAll(existing => Within(existing, root));
        catalog.Instances.RemoveAll(item => InTrackingRoot(item, root));
        if (!catalog.UntrackedDirectories.Any(existing => Same(existing, root))) catalog.UntrackedDirectories.Add(root);
        if (!catalog.Instances.Any(item => item.Id == catalog.SelectedInstanceId))
            catalog.SelectedInstanceId = catalog.Instances.FirstOrDefault()?.Id;
    });

    private static bool InTrackingRoot(GameInstance item, string root) =>
        Within(item.GameDirectoryGroup, root) || Within(item.SourcePath, root);

    private static string TrackingKey(GameInstance item) => Profile(item) is { } profile ? "profile:" + profile
        : item.Source == InstanceSource.Wonder ? "wonder:" + item.Id
        : item.Source is InstanceSource.Prism or InstanceSource.MultiMc ? "prism"
        : "version:" + item.VersionId;

    private static bool MatchesUntracked(UntrackedInstance entry, GameInstance item) =>
        Same(entry.SourcePath, item.SourcePath) && entry.SourceKey == TrackingKey(item);
}
