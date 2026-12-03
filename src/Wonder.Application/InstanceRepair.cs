// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Wonder.Core;

namespace Wonder.Application;

public interface IInstanceRepair
{
    Task<InstanceRepairResult> RepairAsync(GameInstance instance, DownloadOptions options,
        IProgress<DownloadProgress>? progress, CancellationToken ct);
}

public sealed partial class InstanceService
{
    public bool CanRepair => _repair is not null;

    public Task<InstanceRepairResult> RepairAsync(string id, IProgress<DownloadProgress>? progress, CancellationToken ct) =>
        RepairRegisteredInstanceAsync(id, progress, ct, preparingInstance: null);

    private async Task<InstanceRepairResult> RepairRegisteredInstanceAsync(string id, IProgress<DownloadProgress>? progress,
        CancellationToken ct, GameInstance? preparingInstance)
    {
        string? refreshDirectory = null;
        async Task<InstanceRepairResult> RepairFiles(InstanceCatalog catalog)
        {
            var repair = _repair ?? throw new InvalidOperationException("当前环境未提供实例修复服务。");
            var registered = Require(catalog, id);
            var instance = preparingInstance ?? registered with { GlobalSettings = catalog.GlobalSettings };
            foreach (var path in new[] { instance.LibraryDirectory, instance.AssetsDirectory, instance.VersionsDirectory,
                Path.Combine(instance.RootDirectory, "runtime") })
                ValidateContentScope(path);
            using var reservation = _fileCoordinator.ReserveMutation(instance.RootDirectory, instance.LibraryDirectory,
                instance.AssetsDirectory, instance.VersionsDirectory);
            if (instance.NativeConfigurationDiagnostic is not null) refreshDirectory = instance.GameDirectoryGroup;
            return await repair.RepairAsync(instance, _repairOptions?.Invoke() ?? new(), progress, ct).ConfigureAwait(false);
        }
        // Directory scans can also run during launch preparation. Finish any outstanding scan
        // before writing files, then allow a fresh scan to reload a repaired native profile.
        await _discoveryGate.WaitAsync(ct).ConfigureAwait(false);
        InstanceRepairResult result;
        try { result = await RunExclusiveFileOperationAsync(RepairFiles, ct, preparingInstance?.Id).ConfigureAwait(false); }
        finally { _discoveryGate.Release(); }
        if (refreshDirectory is null) return result;
        await ReadGameDirectoryAsync(refreshDirectory).ConfigureAwait(false);
        var diagnostic = Error ?? Catalog.Instances.FirstOrDefault(item => item.Id == id)?.NativeConfigurationDiagnostic;
        return diagnostic is null ? result : result with { NeedsAttention = true, Notes = [.. result.Notes, diagnostic] };
    }
}
