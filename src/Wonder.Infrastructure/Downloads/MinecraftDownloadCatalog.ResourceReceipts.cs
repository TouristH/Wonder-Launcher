// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Wonder.Application;
using Wonder.Core;

namespace Wonder.Infrastructure;

public sealed partial class MinecraftDownloadCatalog
{
    private const string UpdateDirectory = ".wonder-updates";
    private sealed record OwnedFile(string Path, string Sha256, string? ProjectId = null);
    private sealed record ResourceReceipt(ResourceProvider Provider, string? ProjectId, string Version, string? VersionId,
        string Title, string Minecraft, string Loader, string? LoaderVersion, string? ArchiveSha512, IReadOnlyList<OwnedFile> Files)
    {
        public ArchiveFingerprints? Archive { get; init; }
    }
    private static string ReceiptPath(ResourceProject project) => UpdateDirectory + "/" + (project.Kind == DownloadResourceKind.Modpack
        ? "pack" : "mod-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(project.Provider + ":" + project.Id)))) + ".json";
    private static string Relative(string root, string path) => Path.GetRelativePath(root, path).Replace(Path.DirectorySeparatorChar, '/');
    private static async Task<string?> ContentHash(string path, CancellationToken ct)
    {
        if (!File.Exists(path)) return null;
        await using var stream = File.OpenRead(path);
        return Convert.ToHexString(await SHA256.HashDataAsync(stream, ct));
    }
    private static async Task<ResourceReceipt?> ReadReceipt(string path, CancellationToken ct)
    {
        if (!File.Exists(path)) return null;
        await using var stream = File.OpenRead(path);
        var receipt = await JsonSerializer.DeserializeAsync<ResourceReceipt>(stream, cancellationToken: ct);
        if (receipt?.Files is null || receipt.Files.Count > 100000) throw new InvalidDataException("资源安装清单无效。");
        return receipt;
    }
    private static async Task RecordResource(string root, ResourceInstallRequest request, IEnumerable<(string Path, string? Project)> installed,
        string minecraft, string loader, string? loaderVersion, CancellationToken ct, ArchiveFingerprints? archive = null)
    {
        var files = new Dictionary<string, OwnedFile>(WonderPath.Comparer);
        foreach (var (path, owner) in installed)
        {
            var relative = Relative(root, path);
            if (!files.ContainsKey(relative)) files.Add(relative, new(relative, await ContentHash(SafePackPath(root, relative), ct)
                ?? throw new FileNotFoundException("安装缺少已登记的资源文件。", path), owner));
        }
        var local = request.LocalArchivePath is not null;
        var receipt = new ResourceReceipt(request.Project.Provider, local ? null : request.Project.Id, request.Version.VersionNumber,
            local ? null : request.Version.Id, request.Project.Title, minecraft, loader, loaderVersion, request.LocalArchiveSha512, files.Values.ToArray())
            { Archive = archive };
        var destination = SafePath(root, ReceiptPath(request.Project));
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllBytesAsync(temporary, JsonSerializer.SerializeToUtf8Bytes(receipt), ct);
            ct.ThrowIfCancellationRequested();
            File.Move(temporary, destination, true);
        }
        finally { File.Delete(temporary); }
    }
    private static Task RecordInstalledPackAsync(string root, ResourceInstallRequest request, IEnumerable<string> installed,
        string minecraft, string loader, string? loaderVersion, CancellationToken ct, ArchiveFingerprints? archive = null) =>
        RecordResource(root, request, installed.Select(path => (path, (string?)null)), minecraft, loader, loaderVersion, ct, archive);

    public async Task<IReadOnlyList<InstalledResourceVersion>> ReadInstalledAsync(GameInstance instance, CancellationToken ct)
    {
        var root = EffectiveRoot(instance);
        var directory = SafePath(root, UpdateDirectory);
        var found = new List<InstalledResourceVersion>();
        if (!Directory.Exists(directory)) return found;
        foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
        {
            var item = await ReadReceipt(SafePath(root, Relative(root, path)), ct);
            if (item is null) continue;
            var pack = Path.GetFileName(path) == "pack.json";
            var project = item.ProjectId is null ? null : new ResourceProject(item.ProjectId, item.Title, "", pack ? DownloadResourceKind.Modpack : DownloadResourceKind.Mod) { Provider = item.Provider };
            found.Add(new(project, item.Title, item.Version));
        }
        return found.OrderBy(item => item.Title).ToArray();
    }
}
