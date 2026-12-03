// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Wonder.Core;
using static Wonder.Infrastructure.LocalFiles;

namespace Wonder.Infrastructure;

public sealed partial class MinecraftDownloadCatalog
{
    private static readonly HashSet<string> ConfigExtensions = new(StringComparer.OrdinalIgnoreCase)
        { ".json", ".json5", ".toml", ".cfg", ".conf", ".properties", ".yaml", ".yml", ".ini" };
    private static readonly Regex PrivateConfig = new(@"account|password|passwd|secret|token|credential|api[-_ ]?key|private[-_ ]?key|authorization|session[-_ ]?id|username|webhook|\b[A-Z]:\\|/Users/|/home/",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
    private const int MaxConfigBytes = 2 * 1024 * 1024;

    public Task ExportModpackAsync(GameInstance instance, IEnumerable<string> selection, string name, string version, string destination,
        DownloadOptions options, IProgress<string>? progress, CancellationToken ct) =>
        ExportModpackAsync(instance, selection, name, version, destination, ModpackExportMode.ModrinthReferences, false, options, progress, ct);

    public async Task ExportModpackAsync(GameInstance instance, IEnumerable<string> selection, string name, string version, string destination,
        ModpackExportMode mode, bool distributionRightsConfirmed, DownloadOptions options, IProgress<string>? progress, CancellationToken ct)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (mode == ModpackExportMode.EmbedResourceFiles && !distributionRightsConfirmed)
            throw new InvalidOperationException("请先确认有权分发选中的模组、资源包和光影文件。");
        if (string.IsNullOrWhiteSpace(name) || name.Length > 150 || string.IsNullOrWhiteSpace(version) || version.Length > 150)
            throw new ArgumentException("请填写整合包名称和版本（各最多 150 个字符）。");
        if (!Path.IsPathFullyQualified(destination) || !Path.GetExtension(destination).Equals(".mrpack", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("请选择 .mrpack 保存位置。");
        var dependencies = new Dictionary<string,string> { ["minecraft"] = StrictSegment(instance.GameVersion) };
        foreach (var loader in instance.ModLoaders)
        {
            var key = loader.Name.ToLowerInvariant() switch { "fabric" => "fabric-loader", "quilt" => "quilt-loader",
                "forge" => "forge", "neoforge" => "neoforge", _ => throw new InvalidDataException("整合包格式不支持此加载器：" + loader.Name) };
            if (dependencies.Count != 1) throw new InvalidDataException("无法在整合包中声明多个主加载器。");
            dependencies[key] = StrictSegment(loader.Version);
        }
        var root = instance.EffectiveSettings.GameDirectory!;
        var selected = selection.Distinct(WonderPath.Comparer).ToArray();
        if (selected.Length > 50_000) throw new InvalidDataException("整合包文件数量超出限制。");
        var candidates = ListModpackExportFiles(instance, ct).ToDictionary(item => item.RelativePath, WonderPath.Comparer);
        Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
        var temporary = Path.Combine(Path.GetDirectoryName(destination)!, ".wonder-export-" + Guid.NewGuid().ToString("N") + ".tmp");
        try
        {
            using (var archive = ZipFile.Open(temporary, ZipArchiveMode.Create))
            {
                var files = new List<object>();
                long remainingOverrideBytes = 8L * 1024 * 1024 * 1024;
                foreach (var requested in selected)
                {
                    ct.ThrowIfCancellationRequested();
                    if (!candidates.TryGetValue(requested, out var item)) throw new InvalidDataException("无法分享此文件：" + requested);
                    var relative = item.RelativePath;
                    progress?.Report(relative);
                    var path = SafePackPath(root, relative);
                    await using var input = File.OpenRead(path);
                    var size = input.Length;
                    if (size != item.Size) throw new IOException("文件在导出期间已改变：" + relative);
                    if (mode == ModpackExportMode.ModrinthReferences && IsResourcePayload(item))
                    {
                        if (!item.IsMod && !IsPackArchive(relative))
                            throw new InvalidDataException("解压目录中的资源无法按发布归档引用。有分发权时可选择「打包资源文件」：" + relative);
                        var sha512 = Convert.ToHexStringLower(await SHA512.HashDataAsync(input, ct));
                        input.Position = 0;
                        var sha1 = Convert.ToHexStringLower(await SHA1.HashDataAsync(input, ct));
                        var url = await PublishedResourceFile(sha512, sha1, size, relative, options, ct);
                        files.Add(new { path = relative, hashes = new { sha1, sha512 }, downloads = new[] { url }, fileSize = size });
                    }
                    else
                    {
                        if (size > remainingOverrideBytes) throw new InvalidDataException("所选内嵌内容超过整合包导入的 8 GiB 限制。");
                        remainingOverrideBytes -= size;
                        if (ShouldCheckConfigText(item)) await CheckExportConfig(input, relative, ct);
                        await using var output = archive.CreateEntry("overrides/" + relative).Open();
                        await ArchiveEntryContent.CopyExactlyAsync(input, output, size, ct);
                    }
                }
                await using var index = archive.CreateEntry("modrinth.index.json").Open();
                var manifest = JsonSerializer.SerializeToUtf8Bytes(new { formatVersion = 1, game = "minecraft", versionId = version.Trim(),
                    name = name.Trim(), files, dependencies });
                if (manifest.Length > 16 * 1024 * 1024) throw new InvalidDataException("发布文件清单超过整合包导入的 16 MiB 限制。");
                await index.WriteAsync(manifest, ct);
            }
            ct.ThrowIfCancellationRequested();
            File.Move(temporary, destination, true);
        }
        finally { File.Delete(temporary); }
    }

    private static bool IsPackArchive(string path) => path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase) ||
        path.EndsWith(".zip.disabled", StringComparison.OrdinalIgnoreCase);

    private static bool IsShaderSetting(string path) => path.Equals("optionsshaders.txt", StringComparison.OrdinalIgnoreCase) ||
        path.Equals("config/iris.properties", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("shaderpacks/", StringComparison.OrdinalIgnoreCase) && path.Count(character => character == '/') == 1 &&
        path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase);

    private static bool IsResourcePayload(ModpackExportItem item) => item.IsMod || item.Category == ModpackExportCategory.ResourcePacks ||
        item.Category == ModpackExportCategory.ShaderPacks && !IsShaderSetting(item.RelativePath);

    private static bool ShouldCheckConfigText(ModpackExportItem item) =>
        item.Category is ModpackExportCategory.ModConfiguration or ModpackExportCategory.GameSettings ||
        IsShaderSetting(item.RelativePath) || IsWorldConfig(item.RelativePath) ||
        item.RelativePath.Equals("command_history.txt", StringComparison.OrdinalIgnoreCase);

    private static async Task CheckExportConfig(FileStream input, string relative, CancellationToken ct)
    {
        if (input.Length > MaxConfigBytes) throw new InvalidDataException("配置文件过大：" + relative);
        var bytes = new byte[(int)input.Length];
        await input.ReadExactlyAsync(bytes, ct);
        var content = new UTF8Encoding(false, true).GetString(bytes);
        if (content.Contains('\0') || PrivateConfig.IsMatch(content) ||
            relative.Equals("command_history.txt", StringComparison.OrdinalIgnoreCase) &&
            Regex.IsMatch(content, @"(?im)^\s*/(?:login|register|l|reg|changepassword|changepass)\s+"))
            throw new InvalidDataException("配置包含身份信息、凭据字段或本机路径，请取消选择：" + relative);
        input.Position = 0;
    }

    private async Task<string> PublishedResourceFile(string sha512, string sha1, long size, string relative, DownloadOptions options, CancellationToken ct)
    {
        JsonElement json;
        try { json = await GetJson($"{Modrinth}/version_file/{sha512}?algorithm=sha512", options, ct); }
        catch (HttpRequestException ex) when (ex.StatusCode == HttpStatusCode.NotFound) { json = default; }
        foreach (var file in json.Get("files").Items())
            if (sha512.Equals(file.Get("hashes").Get("sha512").Text(), StringComparison.OrdinalIgnoreCase) &&
                sha1.Equals(file.Get("hashes").Get("sha1").Text(), StringComparison.OrdinalIgnoreCase) && Long(file.Get("size")) == size)
                return RequiredUrl(file.Get("url").Text(), "cdn.modrinth.com");
        throw new InvalidDataException("Modrinth 没有与此文件匹配的公开下载引用。有分发权时可选择「打包资源文件」，也可以取消选择：" + relative);
    }
}
