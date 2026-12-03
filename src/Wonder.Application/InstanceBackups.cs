// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Wonder.Core;

namespace Wonder.Application;

public sealed record InstanceBackupPreview(string ArchivePath, string Fingerprint, string InstanceId, string Name, string VersionId,
    InstanceSource Source, DateTimeOffset CreatedAt, bool IncludesSaves, bool PrivateRoot, IReadOnlyList<string> FilePaths, long Bytes)
{
    public int FileCount => FilePaths.Count;
}

public sealed record InstanceRestoreResult(GameInstance Instance, string? PreviousDirectory);

public interface IInstanceBackupFiles
{
    Task WriteBackupAsync(GameInstance instance, bool privateRoot, string archivePath, bool includeSaves, CancellationToken ct);
    Task<InstanceBackupPreview> PreviewBackupAsync(string archivePath, CancellationToken ct);
    Task<InstanceRestoreResult> RestoreBackupAsync(InstanceBackupPreview preview, string destination, string name, GameInstance? original, string? localJava,
        Action<GameInstance> register, CancellationToken ct);
}

public sealed partial class InstanceService
{
    private IInstanceBackupFiles BackupFiles => _files as IInstanceBackupFiles ?? throw new InvalidOperationException("当前环境未提供实例备份服务。");
    public bool CanManageBackups => _files is IInstanceBackupFiles;

    public Task CreateInstanceBackupAsync(string id, string archivePath, bool includeSaves, CancellationToken ct = default) =>
        RunExclusiveFileOperationAsync(async catalog =>
        {
            var source = Require(catalog, id) with { GlobalSettings = catalog.GlobalSettings };
            ValidateBackupLocation(archivePath, source);
            using var reservation = _fileCoordinator.ReserveMutation(source.RootDirectory, source.EffectiveSettings.GameDirectory!, archivePath);
            await BackupFiles.WriteBackupAsync(source, IsPrivateBackupRoot(catalog, source), archivePath, includeSaves, ct);
            return true;
        }, ct);

    public Task<InstanceBackupPreview> PreviewInstanceBackupAsync(string archivePath, CancellationToken ct = default) =>
        BackupFiles.PreviewBackupAsync(archivePath, ct);

    public Task<GameInstance> CloneInstanceAsync(string id, string destination, string name, bool includeSaves, CancellationToken ct = default) =>
        RunExclusiveFileOperationAsync(async catalog =>
        {
            var source = Require(catalog, id) with { GlobalSettings = catalog.GlobalSettings };
            ValidateBackupLocation(destination, source);
            ValidateNewBackupRoot(catalog, destination);
            using var reservation = _fileCoordinator.ReserveMutation(source.RootDirectory, source.EffectiveSettings.GameDirectory!, destination);
            var temporary = Directory.CreateTempSubdirectory("Wonder-clone-").FullName;
            try
            {
                var path = Path.Combine(temporary, "instance.zip");
                await BackupFiles.WriteBackupAsync(source, IsPrivateBackupRoot(catalog, source), path, includeSaves, ct);
                var preview = await BackupFiles.PreviewBackupAsync(path, ct);
                return (await RestoreRegistered(catalog, preview, destination, name, null, LocalJava(source), ct)).Instance;
            }
            finally { Directory.Delete(temporary, true); }
        }, ct);

    public Task<GameInstance> RestoreInstanceBackupAsync(InstanceBackupPreview preview, string newRoot, string name, CancellationToken ct = default) =>
        RunExclusiveFileOperationAsync(async catalog =>
        {
            ValidateNewBackupRoot(catalog, newRoot);
            using var reservation = _fileCoordinator.ReserveMutation(newRoot);
            return (await RestoreRegistered(catalog, preview, newRoot, name, null, null, ct)).Instance;
        }, ct);

    public bool CanRestoreInPlace(string id, InstanceBackupPreview preview)
    {
        lock (_gate)
            return preview.InstanceId == id && preview.Source == InstanceSource.Wonder && preview.PrivateRoot &&
                _catalog.Instances.FirstOrDefault(i => i.Id == id) is { } instance && IsPrivateBackupRoot(_catalog, instance);
    }

    public Task<InstanceRestoreResult> RestoreInstanceInPlaceAsync(string id, InstanceBackupPreview preview, CancellationToken ct = default) =>
        RunExclusiveFileOperationAsync(async catalog =>
        {
            var instance = Require(catalog, id);
            if (!CanRestoreInPlace(id, preview)) throw new InvalidOperationException("原位还原需要同一 ID 的独占 Wonder 实例。请选择还原到新目录。");
            ValidateOwnedPath(instance.RootDirectory);
            ValidateBackupLocation(preview.ArchivePath, instance);
            using var reservation = _fileCoordinator.ReserveMutation(instance.RootDirectory);
            return await RestoreRegistered(catalog, preview, instance.RootDirectory, instance.Name, instance, LocalJava(instance), ct);
        }, ct);

    private Task<InstanceRestoreResult> RestoreRegistered(InstanceCatalog catalog, InstanceBackupPreview preview, string destination,
        string name, GameInstance? original, string? localJava, CancellationToken ct) =>
        BackupFiles.RestoreBackupAsync(preview, destination, name, original, localJava, result =>
        {
            var next = Copy(catalog);
            if (original is not null) next.Instances.RemoveAll(i => i.Id == original.Id);
            next.Instances.Add(result);
            if (!next.GameDirectories.Any(path => Same(path, result.GameDirectoryGroup))) next.GameDirectories.Add(result.GameDirectoryGroup);
            next.SelectedInstanceId = result.Id;
            next.Validate();
            _store.Save(Copy(next), Copy(catalog));
            lock (_gate) { _catalog = next; _browseDirectory = result.GameDirectoryGroup; StatusMessage = "已还原并登记 " + result.Name; }
        }, ct);

    private static string? LocalJava(GameInstance source)
    {
        var java = source.ImportedSettings.Apply(source.Overrides).JavaPath;
        return java is not null && (!Path.IsPathFullyQualified(java) || !Within(java, source.RootDirectory)) ? java : null;
    }

    private static bool IsPrivateBackupRoot(InstanceCatalog catalog, GameInstance instance)
    {
        if (instance.Source != InstanceSource.Wonder || !Same(instance.ResolveSettings(catalog.GlobalSettings).GameDirectory!, instance.RootDirectory) ||
            !Same(instance.DefaultGameDirectory, instance.RootDirectory)) return false;
        try { EnsureNoOtherReferences(catalog, instance.RootDirectory, [instance.Id]); return true; }
        catch (InvalidOperationException) { return false; }
    }

    private static void ValidateBackupLocation(string path, GameInstance source)
    {
        if (!Path.IsPathFullyQualified(path) || Within(path, source.RootDirectory) || Within(path, source.EffectiveSettings.GameDirectory!))
            throw new ArgumentException("请选择实例和实际游戏目录以外的完整路径。");
    }

    private void ValidateNewBackupRoot(InstanceCatalog catalog, string path)
    {
        if (!Path.IsPathFullyQualified(path)) throw new ArgumentException("请输入新实例的完整目录。");
        ValidateOwnedPath(path);
        if (catalog.Instances.Any(i => Within(path, i.RootDirectory) || Within(path, i.ResolveSettings(catalog.GlobalSettings).GameDirectory!)))
            throw new InvalidOperationException("请选择现有实例及其游戏数据目录之外的新位置。");
    }
}
