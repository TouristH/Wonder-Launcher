// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Wonder.Core;

namespace Wonder.Application;

public sealed record ResourceUpdateChange(string Path, string Action);
public sealed record InstalledResourceVersion(ResourceProject? Project, string Title, string Version);
public abstract class ResourceUpdatePlan : IDisposable
{
    public required string InstanceId { get; init; }
    public required string GameDirectory { get; init; }
    public required string OldVersion { get; init; }
    public string? PreviousPackName { get; init; }
    public required string NewVersion { get; init; }
    public required IReadOnlyList<ResourceUpdateChange> Changes { get; init; }
    public bool CanApply { get; init; }
    public abstract void Dispose();
}

public interface IResourceUpdates
{
    Task<IReadOnlyList<InstalledResourceVersion>> ReadInstalledAsync(GameInstance instance, CancellationToken ct);
    Task<ResourceUpdatePlan> PreviewUpdateAsync(GameInstance instance, ResourceProject project, ResourceVersion version,
        IReadOnlyList<ResourceVersion> knownVersions, DownloadOptions options, IProgress<DownloadProgress>? progress, CancellationToken ct,
        ResourceInstallRequest? installedPack = null);
    Task<ResourceUpdatePlan> PreviewLocalPackUpdateAsync(GameInstance instance, ResourceInstallRequest request, DownloadOptions options,
        IProgress<DownloadProgress>? progress, CancellationToken ct);
    Task<ResourceUpdatePlan> PreviewRollbackAsync(GameInstance instance, CancellationToken ct);
    Task ApplyAsync(ResourceUpdatePlan plan, CancellationToken ct);
}

public sealed partial class InstanceService
{
    public async Task ApplyResourceUpdateAsync(string id, IResourceUpdates publisher, ResourceUpdatePlan plan, CancellationToken ct)
    {
        var group = await RunExclusiveFileOperationAsync(catalog =>
        {
            var instance = Require(catalog, id);
            var directory = ResolveContentDirectory(catalog, id);
            if (plan.InstanceId != id || !Same(directory, plan.GameDirectory)) throw new InvalidOperationException("目标实例或游戏目录已经改变，请重新预览。");
            ValidateContentScope(directory);
            return Apply();
            async Task<string> Apply()
            {
                using var reservation = _fileCoordinator.ReserveMutation(directory, instance.RootDirectory);
                await publisher.ApplyAsync(plan, ct).ConfigureAwait(false);
                return instance.GameDirectoryGroup;
            }
        }, ct).ConfigureAwait(false);
        await ReadGameDirectoryAsync(group).ConfigureAwait(false);
    }
}
