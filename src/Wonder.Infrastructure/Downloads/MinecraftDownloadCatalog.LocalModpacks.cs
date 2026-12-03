// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Wonder.Core;
using static Wonder.Infrastructure.LocalFiles;

namespace Wonder.Infrastructure;

public sealed partial class MinecraftDownloadCatalog
{
    public static async Task<LocalModpackPreview> InspectLocalModpackAsync(string path, CancellationToken ct)
    {
        path = Path.GetFullPath(path);
        await using var input = File.OpenRead(path);
        var digest = Convert.ToHexStringLower(await SHA512.HashDataAsync(input, ct));
        input.Position = 0;
        using var archive = new ZipArchive(input, ZipArchiveMode.Read);
        var mr = archive.GetEntry("modrinth.index.json") is not null;
        if (mr == (archive.GetEntry("manifest.json") is not null))
            throw new InvalidDataException("请选择只有一个有效平台清单的 .mrpack 或 CurseForge ZIP。");
        var data = mr ? await ReadModrinthIndex(archive, ct) : await ReadCurseForgeManifest(archive, ct);
        string minecraft, loader; string? loaderVersion;
        int downloads, overrides;
        var contents = new List<string>();
        var optional = new List<string>();
        // Validate paths against an isolated logical root without creating any directories.
        var root = Path.Combine(Path.GetTempPath(), "wonder-pack-preview-" + Guid.NewGuid().ToString("N"));
        if (mr)
        {
            (minecraft, loader, loaderVersion) = ReadModrinthDependencies(data);
            var items = data.Get("files").Items().Where(x => x.Get("env").Get("client").Text() != "unsupported").ToArray();
            foreach (var item in items)
            {
                var relative = item.Get("path").Text() ?? "";
                SafePackPath(root, relative);
                if (item.Get("env").Get("client").Text() == "optional") optional.Add(relative);
                else contents.Add(relative);
            }
            downloads = items.Length;
            var entries = PlanCurseForgeOverrides(archive, root, "overrides", ct)
                .Concat(PlanCurseForgeOverrides(archive, root, "client-overrides", ct)).ToArray();
            overrides = entries.Length;
            contents.AddRange(entries.Select(item => item.Entry.FullName));
        }
        else
        {
            var game = data.Get("minecraft");
            minecraft = StrictSegment(game.Get("version").Text() ?? "");
            (loader, loaderVersion) = CurseForgePackLoader(game.Get("modLoaders"));
            var files = data.Get("files");
            foreach (var item in files.Items())
            {
                var label = CurseForgeReferenceId(item);
                if (item.Get("required").Boolean() == false) optional.Add(label);
                else contents.Add(label);
            }
            downloads = ReadCurseForgeReferences(files, optional.ToHashSet()).Count;
            var entries = PlanCurseForgeOverrides(archive, root, StrictSegment(data.Get("overrides").Text() ?? "overrides"), ct);
            overrides = entries.Count;
            contents.AddRange(entries.Select(item => item.Entry.FullName));
        }
        return new(path, digest, mr ? ResourceProvider.Modrinth : ResourceProvider.CurseForge,
            NonEmpty(data.Get("name").Text()) ?? Path.GetFileNameWithoutExtension(path),
            NonEmpty(data.Get(mr ? "versionId" : "version").Text()) ?? "1", minecraft, loader, loaderVersion, downloads, overrides, contents, optional);
    }

    private static async Task<JsonElement> ReadModrinthIndex(ZipArchive archive, CancellationToken ct)
    {
        var entry = archive.GetEntry("modrinth.index.json") ?? throw new InvalidDataException("整合包缺少 modrinth.index.json。");
        using var doc = JsonDocument.Parse(await ArchiveEntryContent.ReadAsync(entry, 16 * 1024 * 1024, ct), new() { MaxDepth = 64 });
        var index = doc.RootElement;
        if (index.Get("formatVersion").Number() != 1 || index.Get("game").Text() != "minecraft" ||
            index.Get("files").ValueKind != JsonValueKind.Array || index.Get("files").GetArrayLength() > 50_000)
            throw new InvalidDataException("不支持的整合包格式或文件列表。");
        return index.Clone();
    }

    private static (string Game, string Loader, string? Version) ReadModrinthDependencies(JsonElement index)
    {
        var deps = index.Get("dependencies");
        var game = StrictSegment(deps.Get("minecraft").Text() ?? throw new InvalidDataException("整合包缺少 Minecraft 版本。"));
        var loaders = new[] { ("fabric-loader", "fabric"), ("quilt-loader", "quilt"), ("forge", "forge"), ("neoforge", "neoforge") }
            .Where(pair => deps.Get(pair.Item1).Text() is not null).ToArray();
        if (loaders.Length > 1) throw new InvalidDataException("整合包声明多个不兼容加载器。");
        return loaders.Length == 0 ? (game, "vanilla", null) : (game, loaders[0].Item2, StrictSegment(deps.Get(loaders[0].Item1).Text()!));
    }

    private sealed record ArchiveFingerprints(long Size, string Sha1, string Md5);

    private async Task<bool> MatchesPublishedArchive(ResourceReceipt receipt, ResourceProject project, IReadOnlyList<ResourceVersion> versions,
        DownloadOptions options, CancellationToken ct)
    {
        if (receipt.ArchiveSha512 is not { Length: 128 } digest || !digest.All(char.IsAsciiHexDigit)) return false;
        foreach (var version in versions.Where(v => v.ProjectId == project.Id))
        foreach (var file in version.Files)
        {
            ct.ThrowIfCancellationRequested();
            if (file.HashAlgorithm.Equals("SHA512", StringComparison.OrdinalIgnoreCase) &&
                string.Equals(digest, file.Hash, StringComparison.OrdinalIgnoreCase)) return true;
            if (receipt.Archive is not { } local || file.Hash is null || file.Size is { } size && size != local.Size) continue;
            var fingerprint = file.HashAlgorithm.ToUpperInvariant() switch { "SHA1" => local.Sha1, "MD5" => local.Md5, _ => null };
            if (!file.Hash.Equals(fingerprint, StringComparison.OrdinalIgnoreCase)) continue;
            // A shorter platform hash locates the candidate. Verify the actual publisher archive against our original SHA-512.
            var url = project.Provider == ResourceProvider.CurseForge ? CurseForgeCdnUrl(file.Url) : RequiredUrl(file.Url, "cdn.modrinth.com");
            if (url is null) continue;
            var temporary = Directory.CreateTempSubdirectory("wonder-pack-origin-");
            try
            {
                var expected = new DownloadFile(url, Path.Combine(temporary.FullName, "archive"), digest, "SHA512", local.Size);
                await engine.DownloadAsync(expected, options, null, ct);
                if (await MatchesHash(expected, ct)) return true;
            }
            finally { temporary.Delete(true); }
        }
        return false;
    }

    private async Task<ArchiveFingerprints?> PreparePackArchive(ResourceInstallRequest request, string destination, string extension, DownloadOptions options,
        IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        if (request.LocalArchivePath is null)
        {
            var file = request.Version.Files.FirstOrDefault(x => x.Destination.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                ?? throw new InvalidDataException(request.Version.DownloadUnavailableReason ?? "版本没有可下载的整合包文件。");
            await engine.DownloadAsync(file with { Destination = destination }, options, progress, ct);
            return null;
        }
        if (!Path.IsPathFullyQualified(request.LocalArchivePath) || request.LocalArchiveSha512 is not { Length: 128 } sha ||
            !sha.All(char.IsAsciiHexDigit) || WonderPath.Comparer.Equals(Path.GetFullPath(request.LocalArchivePath), destination))
            throw new InvalidDataException("本地整合包路径或校验值无效。");
        await using var source = File.OpenRead(request.LocalArchivePath);
        await using var output = new FileStream(destination, FileMode.Create, FileAccess.Write, FileShare.None);
        using var sha512 = IncrementalHash.CreateHash(HashAlgorithmName.SHA512);
        using var sha1 = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        using var md5 = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
        var buffer = new byte[81920];
        int count;
        while ((count = await source.ReadAsync(buffer, ct)) > 0)
        {
            sha512.AppendData(buffer, 0, count); sha1.AppendData(buffer, 0, count); md5.AppendData(buffer, 0, count);
            await output.WriteAsync(buffer.AsMemory(0, count), ct);
        }
        if (!Convert.ToHexString(sha512.GetHashAndReset()).Equals(sha, StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("本地整合包在预览后已改变，请重新选择并确认。");
        return new(output.Length, Convert.ToHexStringLower(sha1.GetHashAndReset()), Convert.ToHexStringLower(md5.GetHashAndReset()));
    }
}
