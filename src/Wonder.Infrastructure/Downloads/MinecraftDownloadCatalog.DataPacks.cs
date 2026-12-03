// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Wonder.Core;

namespace Wonder.Infrastructure;

public sealed partial class MinecraftDownloadCatalog
{
    private static string DataPackDirectory(ResourceInstallRequest request) => DataPackDirectory(request, out _);

    private static string DataPackDirectory(ResourceInstallRequest request, out string? identity)
    {
        if (request.DataPackWorld is not { IsValid: true } selected)
            throw new InvalidDataException("此资源需要安装到一个世界，请先选择 Java 版存档。");
        var world = "saves/" + StrictSegment(selected.DirectoryName);
        var directory = new DirectoryInfo(SafePath(request.TargetDirectory, world));
        InstanceFileOperations.EnsurePathWithoutLinks(directory.FullName);
        identity = LinuxFileIdentity.Read(directory.FullName);
        if (!directory.Exists || !selected.Matches(identity, directory.CreationTimeUtc) ||
            !InstanceFileOperations.IsJavaWorld(directory.FullName))
            throw new InvalidDataException("所选世界已被移动、替换或无法读取 Java 版存档，请重新选择：" + selected.DirectoryName);
        var target = world + "/datapacks";
        if (File.Exists(SafePath(request.TargetDirectory, target))) throw new IOException("世界中的 datapacks 已被同名文件占用。");
        return target;
    }

    private async Task InstallDataPackFiles(ResourceInstallRequest request, IEnumerable<DownloadFile> files, HashSet<string> worldFiles,
        DownloadOptions options, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        // Stable staged paths let the download engine resume its verified parts after a pause or restart.
        // The selected world can disappear while the network is busy. Create its datapacks directory only at publication.
        var root = request.TargetDirectory;
        var staged = new Dictionary<string, DownloadFile>(WonderPath.Comparer);
        foreach (var file in files)
        {
            ct.ThrowIfCancellationRequested();
            if (File.Exists(file.Destination)) continue;
            var identity = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(file.Destination + "\n" + file.Url + "\n" + file.Hash)));
            staged.Add(file.Destination, file with { Destination = SafePath(root, ".wonder-datapack-downloads/" + identity) });
        }
        if (staged.Count > 0) await engine.DownloadManyAsync(staged.Values.ToArray(), options, progress, ct);
        _ = DataPackDirectory(request);
        foreach (var path in worldFiles)
        {
            ct.ThrowIfCancellationRequested();
            var candidate = staged.TryGetValue(path, out var file) ? file.Destination : path;
            InstanceFileOperations.EnsurePathWithoutLinks(candidate);
            using var zip = ZipFile.OpenRead(candidate);
            var metadata = zip.GetEntry("pack.mcmeta") ?? throw new InvalidDataException("数据包 ZIP 根目录缺少 pack.mcmeta：" + Path.GetFileName(path));
            using var json = JsonDocument.Parse(await ArchiveEntryContent.ReadAsync(metadata, 1024 * 1024, ct));
            if (json.RootElement.ValueKind != JsonValueKind.Object || !json.RootElement.TryGetProperty("pack", out var pack) || pack.ValueKind != JsonValueKind.Object)
                throw new InvalidDataException("数据包 ZIP 的 pack.mcmeta 无效：" + Path.GetFileName(path));
        }
        // Validate every target again before publishing any dependency. Move never overwrites a new player file.
        foreach (var file in files)
        {
            var path = SafePath(root, Relative(root, file.Destination));
            if (Directory.Exists(path)) throw new IOException("目标文件名已被目录占用：" + path);
            if (File.Exists(path) && !await MatchesHash(file, ct)) throw new IOException("目标已存在不同文件，未覆盖：" + path);
            if (!File.Exists(path) && !staged.ContainsKey(path)) throw new IOException("已安装的依赖在下载期间消失，请重试：" + path);
        }
        ct.ThrowIfCancellationRequested();
        _ = DataPackDirectory(request);
        var added = new List<(string Path, DownloadFile Cached, DateTime Created, string? Identity)>();
        try
        {
            foreach (var (path, cached) in staged)
            {
                ct.ThrowIfCancellationRequested();
                var destination = SafePath(root, Relative(root, path));
                var source = SafePath(root, Relative(root, cached.Destination));
                if (File.Exists(destination) && await MatchesHash(cached with { Destination = destination }, ct)) continue;
                Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
                var created = File.GetCreationTimeUtc(source);
                var identity = LinuxFileIdentity.Read(source);
                File.Move(source, destination);
                added.Add((destination, cached, created, identity));
            }
            ct.ThrowIfCancellationRequested();
        }
        catch (Exception failure)
        {
            var retained = new List<string>();
            foreach (var (path, cached, created, identity) in added.AsEnumerable().Reverse())
            {
                try
                {
                    if (worldFiles.Contains(path)) _ = DataPackDirectory(request);
                    var destination = SafePath(root, Relative(root, path));
                    if (!File.Exists(destination)) continue;
                    var sameFile = identity is null ? File.GetCreationTimeUtc(destination) == created : LinuxFileIdentity.Read(destination) == identity;
                    if (!sameFile || !await MatchesHash(cached with { Destination = destination }, CancellationToken.None))
                    { retained.Add(path); continue; }
                    File.Move(destination, SafePath(root, Relative(root, cached.Destination)));
                }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidDataException)
                { retained.Add(path); }
            }
            if (retained.Count != 0)
                throw new IOException(failure.Message + "。以下文件已改变或无法撤回，请检查：" + string.Join("、", retained), failure);
            throw;
        }
    }
}
