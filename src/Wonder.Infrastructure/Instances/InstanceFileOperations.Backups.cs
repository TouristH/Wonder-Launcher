// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Wonder.Application;
using Wonder.Core;
using static Wonder.Infrastructure.LocalFiles;

namespace Wonder.Infrastructure;

public sealed partial class InstanceFileOperations : IInstanceBackupFiles
{
    private sealed record BackupFile(string Path, string Sha256, long Length);
    private sealed record BackupManifest(int Format, string InstanceId, string Name, string VersionId, InstanceSource Source,
        DateTimeOffset CreatedAt, bool IncludesSaves, bool PrivateRoot, InstanceSettings Settings, string? RelativeJava, List<BackupFile> Files);
    private const string ManifestEntry = "wonder-backup.json";
    private const int MaximumFiles = 500000;
    private const int MaximumManifestBytes = 64 * 1024 * 1024;

    public async Task WriteBackupAsync(GameInstance instance, bool privateRoot, string archivePath, bool includeSaves, CancellationToken ct)
    {
        instance.Validate();
        ValidatePath(archivePath);
        if (File.Exists(archivePath) || Directory.Exists(archivePath)) throw new IOException("备份目标已存在，请选择新文件：" + archivePath);
        var sources = BackupSources(instance, privateRoot, includeSaves, ct);
        if (sources.Count > MaximumFiles) throw new InvalidDataException("实例备份文件数量超过限制。");
        var temporary = archivePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            using (var zip = new ZipArchive(file, ZipArchiveMode.Create))
            {
                var files = new List<BackupFile>(sources.Count);
                foreach (var (relative, source) in sources)
                {
                    ct.ThrowIfCancellationRequested();
                    EnsurePathWithoutLinks(source);
                    await using var input = File.OpenRead(source);
                    var entry = zip.CreateEntry("files/" + relative, CompressionLevel.Fastest);
                    if (!OperatingSystem.IsWindows()) entry.ExternalAttributes = ((int)File.GetUnixFileMode(source) & 0x1ff) << 16;
                    var time = File.GetLastWriteTimeUtc(source);
                    if (time.Year is >= 1980 and < 2108) entry.LastWriteTime = time;
                    using var hash = SHA256.Create();
                    using var output = entry.Open();
                    using var tee = new CryptoStream(output, hash, CryptoStreamMode.Write, leaveOpen: true);
                    var length = input.Length;
                    await ArchiveEntryContent.CopyExactlyAsync(input, tee, length, ct);
                    tee.FlushFinalBlock();
                    files.Add(new(relative, Convert.ToHexString(hash.Hash!), length));
                }
                var settings = instance.ImportedSettings.Apply(instance.Overrides);
                var java = settings.JavaPath;
                var relativeJava = java is not null && Path.IsPathFullyQualified(java) && IsBackupChild(java, instance.RootDirectory)
                    ? Path.GetRelativePath(instance.RootDirectory, java).Replace(Path.DirectorySeparatorChar, '/') : null;
                if (relativeJava is not null && !sources.ContainsKey(relativeJava)) relativeJava = null;
                var manifest = new BackupManifest(1, instance.Id, instance.Name, instance.VersionId, instance.Source, DateTimeOffset.UtcNow,
                    includeSaves, privateRoot, settings with { JavaPath = null, GameDirectory = null }, relativeJava, files);
                var bytes = JsonSerializer.SerializeToUtf8Bytes(manifest);
                if (bytes.Length > MaximumManifestBytes) throw new InvalidDataException("实例备份清单超过大小限制。");
                using var outputManifest = zip.CreateEntry(ManifestEntry, CompressionLevel.Fastest).Open();
                await outputManifest.WriteAsync(bytes, ct);
            }
            ct.ThrowIfCancellationRequested();
            File.Move(temporary, archivePath);
        }
        finally { File.Delete(temporary); }
    }

    public Task<InstanceBackupPreview> PreviewBackupAsync(string archivePath, CancellationToken ct) => Task.Run(async () =>
    {
        ValidatePath(archivePath);
        using var archive = ZipFile.OpenRead(archivePath);
        return (await ReadBackup(archive, archivePath, ct)).Preview;
    }, ct);

    private static async Task<(BackupManifest Manifest, InstanceBackupPreview Preview)> ReadBackup(ZipArchive zip, string path, CancellationToken ct)
    {
        if (zip.Entries.Count < 1 || zip.Entries.Count > MaximumFiles + 1 || zip.GetEntry(ManifestEntry) is not { } entry)
            throw new InvalidDataException("所选文件缺少 Wonder 实例备份清单。");
        var bytes = await ArchiveEntryContent.ReadAsync(entry, MaximumManifestBytes, ct);
        var data = JsonSerializer.Deserialize<BackupManifest>(bytes) ?? throw new InvalidDataException("备份清单为空。");
        if (data.Format != 1 || data.Files is null || data.Files.Count + 1 != zip.Entries.Count || data.Settings is null ||
            data.Settings.GameDirectory is not null || data.Settings.JavaPath is not null || !Enum.IsDefined(data.Source) ||
            string.IsNullOrWhiteSpace(data.Name) || data.Name.Length > 120 || data.Name.Any(char.IsControl) || string.IsNullOrEmpty(data.InstanceId))
            throw new InvalidDataException("备份清单格式无效。");
        data.Settings.Validate();
        Segment(data.VersionId);
        if (data.RelativeJava is not null) CheckBackupPath(data.RelativeJava);
        var paths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        long size = 0;
        foreach (var file in data.Files)
        {
            ct.ThrowIfCancellationRequested();
            CheckBackupPath(file.Path);
            var name = file.Path.Split('/')[0];
            if (ExcludedPrivateName(name) || !data.IncludesSaves && (name.Equals("saves", StringComparison.OrdinalIgnoreCase) ||
                file.Path.StartsWith(PrismCopy + "/.minecraft/saves/", StringComparison.OrdinalIgnoreCase)) ||
                !paths.Add(file.Path) || file.Sha256 is not { Length: 64 } || !file.Sha256.All(char.IsAsciiHexDigit) || file.Length < 0 ||
                zip.GetEntry("files/" + file.Path) is not { } payload || payload.Length != file.Length)
                throw new InvalidDataException("备份文件清单与归档不符：" + file.Path);
            size = checked(size + file.Length);
        }
        if (data.RelativeJava is not null && !paths.Contains(data.RelativeJava)) throw new InvalidDataException("备份引用了归档外的 Java。");
        return (data, new(Path.GetFullPath(path), Convert.ToHexString(SHA256.HashData(bytes)), data.InstanceId, data.Name, data.VersionId,
            data.Source, data.CreatedAt, data.IncludesSaves, data.PrivateRoot, Array.AsReadOnly(paths.Order(StringComparer.OrdinalIgnoreCase).ToArray()), size));
    }

    private static void CheckBackupPath(string relative)
    {
        if (string.IsNullOrEmpty(relative) || relative.Contains('\\') || relative.Contains(':') || Path.IsPathRooted(relative))
            throw new InvalidDataException("备份路径无效：" + relative);
        foreach (var part in relative.Split('/'))
        {
            Segment(part);
            var stem = part.Split('.')[0].ToUpperInvariant();
            if (part.Any(char.IsControl) || part.EndsWith('.') || part.EndsWith(' ') || stem is "CON" or "PRN" or "AUX" or "NUL" ||
                stem.Length == 4 && (stem.StartsWith("COM") || stem.StartsWith("LPT")) && char.IsAsciiDigit(stem[3]))
                throw new InvalidDataException("备份文件名无效：" + relative);
        }
    }

    public async Task<InstanceRestoreResult> RestoreBackupAsync(InstanceBackupPreview preview, string destination, string name, GameInstance? original, string? localJava,
        Action<GameInstance> register, CancellationToken ct)
    {
        ValidatePath(destination);
        ValidatePath(preview.ArchivePath);
        if (string.IsNullOrWhiteSpace(name) || name.Length > 120 || name.Any(char.IsControl)) throw new ArgumentException("实例名称必须为 1 到 120 个可显示字符。");
        var parent = Path.GetDirectoryName(destination)!;
        if (!Directory.Exists(parent)) throw new DirectoryNotFoundException("目标父目录不存在：" + parent);
        if (original is null && Path.Exists(destination)) throw new IOException("目标目录已存在，请选择全新的目录：" + destination);
        using var archive = ZipFile.OpenRead(preview.ArchivePath);
        var (manifest, actual) = await ReadBackup(archive, preview.ArchivePath, ct);
        if (actual.Fingerprint != preview.Fingerprint) throw new IOException("备份已变化，请重新预览并确认。");
        if (original is not null && (original.Id != actual.InstanceId || !actual.PrivateRoot || original.Source != InstanceSource.Wonder ||
            !WonderPath.Comparer.Equals(original.RootDirectory, destination))) throw new InvalidOperationException("备份和原实例不匹配。");
        var prism = manifest.Source is InstanceSource.Prism or InstanceSource.MultiMc;
        var replacingDirectory = original is not null && Directory.Exists(destination);
        var stage = Directory.CreateDirectory(Path.Combine(parent, ".wonder-restore-" + Guid.NewGuid().ToString("N"))).FullName;
        string? previous = null;
        var published = false;
        try
        {
            foreach (var item in manifest.Files)
            {
                ct.ThrowIfCancellationRequested();
                var file = Under(stage, item.Path);
                await ArchiveEntryContent.ExtractAsync(archive.GetEntry("files/" + item.Path)!, file, ct, preserveFileMetadata: true);
                await using var input = File.OpenRead(file);
                if (!Convert.ToHexString(await SHA256.HashDataAsync(input, ct)).Equals(item.Sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("备份文件 SHA-256 校验失败：" + item.Path);
            }
            var config = WonderInstanceConfigurationStore.FileName;
            if (replacingDirectory)
            {
                if (WonderInstanceConfigurationStore.ReadIdentity(destination) != original!.Id) throw new IOException("目标实例身份已变化。");
                foreach (var path in Directory.EnumerateFileSystemEntries(destination))
                {
                    var item = Path.GetFileName(path);
                    if (ExcludedPrivateName(item) || !manifest.IncludesSaves && item.Equals("saves", StringComparison.OrdinalIgnoreCase))
                        await CopyPreserved(path, Path.Combine(stage, item), ct);
                }
            }
            if (prism)
            {
                var local = Under(stage, PrismCopy);
                Directory.CreateDirectory(Path.Combine(local, ".minecraft"));
                await File.WriteAllTextAsync(Path.Combine(stage, manifest.Source == InstanceSource.Prism ? "prismlauncher.cfg" : "multimc.cfg"), "[General]\n", ct);
                await File.WriteAllTextAsync(Path.Combine(local, "instance.cfg"), "[General]\nname=" + name + "\n", ct);
            }
            else
            {
                if (original is null) WonderInstanceConfigurationStore.Create(stage, name, manifest.VersionId, null);
                else if (!replacingDirectory) WonderInstanceConfigurationStore.CreateRestoredIdentity(stage, original, manifest.VersionId);
                var staged = original is null ? WonderInstanceConfigurationStore.Read(stage) :
                    original with { RootDirectory = stage, SourcePath = stage, VersionId = manifest.VersionId };
                var settings = manifest.Settings with { JavaPath = manifest.RelativeJava is { } java ? Under(stage, java) : localJava, GameDirectory = null };
                var bytes = WonderInstanceConfigurationStore.Serialize(staged with { Name = name, VersionId = manifest.VersionId, Overrides = settings });
                await File.WriteAllBytesAsync(Path.Combine(stage, config), bytes, ct);
            }
            ct.ThrowIfCancellationRequested();
            if (replacingDirectory)
            {
                var recovery = Path.Combine(parent, ".wonder-before-restore", Guid.NewGuid().ToString("N"));
                EnsurePathWithoutLinks(recovery);
                Directory.CreateDirectory(recovery);
                previous = Path.Combine(recovery, Path.GetFileName(destination));
                Directory.Move(destination, previous);
            }
            Directory.Move(stage, destination);
            published = true;
            var restored = prism ? (await new InstanceDiscovery().DiscoverAsync(Under(destination, PrismCopy), ct)).Instances.Single()
                with { Overrides = manifest.Settings with { JavaPath = manifest.RelativeJava is { } restoredJava ? Under(destination, restoredJava) : localJava } }
                : WonderInstanceConfigurationStore.Read(destination);
            register(restored);
            return new(restored, previous);
        }
        catch
        {
            if (published) Directory.Move(destination, stage);
            if (previous is not null && Directory.Exists(previous)) Directory.Move(previous, destination);
            throw;
        }
        finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
    }

    private static async Task CopyPreserved(string source, string target, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        EnsurePathWithoutLinks(source);
        if (Directory.Exists(source))
        {
            Directory.CreateDirectory(target);
            foreach (var child in Directory.EnumerateFileSystemEntries(source))
                await CopyPreserved(child, Path.Combine(target, Path.GetFileName(child)), ct);
            return;
        }
        await using var input = File.OpenRead(source);
        await using var output = new FileStream(target, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        await input.CopyToAsync(output, ct);
    }
}
