// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Wonder.Application;
using Wonder.Core;

namespace Wonder.Infrastructure;

public sealed partial class MinecraftDownloadCatalog : IResourceUpdates
{
    private sealed record UpdateWrite(string Path, string? Before, string? After, string? Source);
    private sealed class UpdatePlan(string temporary, MinecraftDownloadCatalog owner) : ResourceUpdatePlan
    {
        public MinecraftDownloadCatalog Owner => owner;
        public required IReadOnlyList<UpdateWrite> Writes { get; init; }
        public string? Head { get; init; }
        public bool Rollback { get; init; }
        public string? Parent { get; init; }
        public string? RestoreId { get; init; }
        public override void Dispose() { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); }
    }

    private static bool MatchesPackRuntime(GameInstance instance, string game, string loader, string? version) =>
        instance.GameVersion == game && (loader == "vanilla" ? instance.ModLoaders.Count == 0 :
            instance.ModLoaders.Any(item => item.Name.Equals(loader, StringComparison.OrdinalIgnoreCase) && item.Version == version));

    private static string FinishStagedPack(string root, GameInstance instance, string version, bool runtimeChanged)
    {
        if (runtimeChanged)
        {
            if (instance.Source != InstanceSource.Wonder || !WonderPath.Comparer.Equals(instance.RootDirectory, instance.EffectiveSettings.GameDirectory))
                throw new InvalidOperationException("此版本更换 Minecraft 或加载器。请为共享游戏目录或其他启动器的实例新建整合包实例。");
            WonderInstanceConfigurationStore.Create(root, instance.Name, version, null);
            var oldPath = SafePath(instance.RootDirectory, WonderInstanceConfigurationStore.FileName);
            if (WonderInstanceConfigurationStore.Read(instance.RootDirectory).Id != instance.Id)
                throw new InvalidDataException("原实例标识不匹配。");
            var original = JsonNode.Parse(File.ReadAllBytes(oldPath))!.AsObject();
            var staged = SafePath(root, WonderInstanceConfigurationStore.FileName);
            var target = JsonNode.Parse(File.ReadAllBytes(staged))!.AsObject();
            foreach (var key in new[] { "versionId", "gameVersion", "modLoaders" }) original[key] = target[key]?.DeepClone();
            File.WriteAllText(staged, original.ToJsonString());
        }
        return root;
    }

    private static bool PlayerData(string path)
    {
        var segment = path.Split('/')[0];
        return path.Equals("command_history.txt", StringComparison.OrdinalIgnoreCase) || path.Equals("hotbar.nbt", StringComparison.OrdinalIgnoreCase) ||
            IsModpackMapData(path) || IsShaderSetting(path) ||
            new[] { "saves", "screenshots", "backups", "logs", "crash-reports", "server-resource-packs" }.Contains(segment, StringComparer.OrdinalIgnoreCase) ||
            segment.StartsWith("options", StringComparison.OrdinalIgnoreCase) && segment.EndsWith(".txt", StringComparison.OrdinalIgnoreCase) ||
            segment.Equals("servers.dat", StringComparison.OrdinalIgnoreCase) || segment.Equals("servers.dat_old", StringComparison.OrdinalIgnoreCase);
    }
    private static bool Config(string path) => path.StartsWith("config/", StringComparison.OrdinalIgnoreCase) ||
        path.StartsWith("defaultconfigs/", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".properties", StringComparison.OrdinalIgnoreCase);
    private static string EffectiveRoot(GameInstance instance) => Path.GetFullPath(instance.EffectiveSettings.GameDirectory!);

    public Task<ResourceUpdatePlan> PreviewUpdateAsync(GameInstance instance, ResourceProject project, ResourceVersion version,
        IReadOnlyList<ResourceVersion> knownVersions, DownloadOptions options, IProgress<DownloadProgress>? progress, CancellationToken ct,
        ResourceInstallRequest? installedPack = null) =>
        PreviewChange(instance, project, version, knownVersions, options, progress, ct, installedPack, null);

    public Task<ResourceUpdatePlan> PreviewLocalPackUpdateAsync(GameInstance instance, ResourceInstallRequest request, DownloadOptions options,
        IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        if (request.Project.Kind != DownloadResourceKind.Modpack || request.LocalArchivePath is null)
            throw new ArgumentException("请选择本地整合包归档。");
        return PreviewChange(instance, request.Project, request.Version, [], options, progress, ct, null, request);
    }

    private async Task<ResourceUpdatePlan> PreviewChange(GameInstance instance, ResourceProject project, ResourceVersion version,
        IReadOnlyList<ResourceVersion> knownVersions, DownloadOptions options, IProgress<DownloadProgress>? progress, CancellationToken ct,
        ResourceInstallRequest? installedPack, ResourceInstallRequest? localUpdate)
    {
        if (project.Kind is not (DownloadResourceKind.Mod or DownloadResourceKind.Modpack) || project.Id != version.ProjectId)
            throw new ArgumentException("请选择当前项目的模组或整合包版本。");
        if (localUpdate is null) EnsureDownloadable(version, project.Provider);
        var root = EffectiveRoot(instance);
        var head = ReadHead(root);
        if (ReadMarker(root, "pending") is not null) throw new IOException("上次更新中断，请先运行「还原上次更新」。");
        var receiptPath = ReceiptPath(project);
        var receiptBefore = await ContentHash(SafePath(root, receiptPath), ct);
        var settingsBefore = project.Kind == DownloadResourceKind.Modpack && instance.Source == InstanceSource.Wonder
            ? await ContentHash(SafePath(root, WonderInstanceConfigurationStore.FileName), ct) : null;
        var current = await ReadReceipt(SafePath(root, receiptPath), ct);
        if (current is null && project.Kind == DownloadResourceKind.Mod)
            current = await IdentifyInstalledMod(root, project, knownVersions, ct);
        if (current is null && project.Kind == DownloadResourceKind.Modpack && installedPack is not null)
            current = await HistoricalPackReceipt(instance, installedPack, project, options, progress, ct);
        if (current is null) throw new InvalidOperationException("未找到此项目的安装清单或能与发布版本匹配的旧文件。请确认目标实例。缺少原安装记录的历史整合包可另建实例安装。");
        var localMatch = current.ProjectId is null && current.Provider == project.Provider && localUpdate is null &&
            await MatchesPublishedArchive(current, project, knownVersions, options, ct);
        var explicitlyLocal = localUpdate is not null && current.ProjectId is null;
        if (current.Provider != project.Provider || current.ProjectId != project.Id && !localMatch && !explicitlyLocal)
            throw new InvalidOperationException("该实例的整合包来源与此项目不匹配，无法核实本地归档的发布版本。");
        if (current.VersionId == version.Id || explicitlyLocal && current.ArchiveSha512 == localUpdate!.LocalArchiveSha512)
            throw new InvalidOperationException("该实例已经安装所选版本。");
        var temporary = Directory.CreateTempSubdirectory("Wonder-resource-update-").FullName;
        try
        {
            var target = Path.Combine(temporary, "target");
            string staged;
            if (project.Kind == DownloadResourceKind.Mod)
            {
                staged = Directory.CreateDirectory(target).FullName;
                var loader = instance.ModLoaders.Select(item => item.Name.ToLowerInvariant()).FirstOrDefault(name => version.Loaders.Contains(name)) ?? "vanilla";
                await InstallResourceAsync(new(project, version, target, instance.GameVersion, loader), options, progress, ct);
            }
            else
            {
                var request = localUpdate is null
                    ? new ResourceInstallRequest(project, version, target, InstanceName: instance.Name, JavaPath: instance.EffectiveSettings.JavaPath)
                    : localUpdate with { TargetDirectory = target, InstanceName = instance.Name, JavaPath = instance.EffectiveSettings.JavaPath, InstallInCollection = false };
                staged = project.Provider == ResourceProvider.CurseForge ? await InstallCurseForgeModpack(request, options, progress, ct, instance)
                    : await InstallModpack(request, options, progress, ct, instance);
            }
            var incoming = await ReadReceipt(SafePath(staged, receiptPath), ct) ?? throw new InvalidDataException("新版本没有生成安装清单。");
            var changes = new List<ResourceUpdateChange>();
            var writes = new List<UpdateWrite>();
            var conflict = false;
            var shared = await OtherResourceFiles(root, receiptPath, ct);
            var old = current.Files.ToDictionary(item => item.Path, WonderPath.Comparer);
            var next = incoming.Files.ToDictionary(item => item.Path, WonderPath.Comparer);
            var disabledOwners = current.Files.Where(f => f.ProjectId is not null && !File.Exists(SafePackPath(root, f.Path)) &&
                File.Exists(SafePackPath(root, f.Path + ".disabled"))).Select(f => f.ProjectId!).ToHashSet();
            foreach (var relative in old.Keys.Union(next.Keys, WonderPath.Comparer))
            {
                ct.ThrowIfCancellationRequested();
                old.TryGetValue(relative, out var prior);
                next.TryGetValue(relative, out var wanted);
                var path = SafePackPath(root, relative);
                if (PlayerData(relative)) { changes.Add(new(relative, "保留玩家数据")); continue; }
                var modifiedPath = relative;
                if (relative.StartsWith("mods/", StringComparison.OrdinalIgnoreCase) && !File.Exists(path) &&
                    (File.Exists(SafePackPath(root, relative + ".disabled")) || wanted?.ProjectId is { } owner && disabledOwners.Contains(owner)))
                    modifiedPath += ".disabled";
                var actual = await ContentHash(SafePackPath(root, modifiedPath), ct);
                if (string.Equals(actual, wanted?.Sha256, StringComparison.OrdinalIgnoreCase)) continue;
                if (shared.Contains(relative) && actual is not null)
                {
                    var replacingSharedRelease = prior?.ProjectId is { } dependency && incoming.Files.Any(file =>
                        file.ProjectId == dependency && !WonderPath.Comparer.Equals(file.Path, relative));
                    if (wanted is not null || replacingSharedRelease) { conflict = true; changes.Add(new(modifiedPath, "冲突：其他已安装项目也使用此依赖版本")); }
                    else changes.Add(new(modifiedPath, "保留其他项目的依赖"));
                    continue;
                }
                if (prior is not null && actual is null && Config(relative) ||
                    actual is not null && (prior is null || !string.Equals(actual, prior.Sha256, StringComparison.OrdinalIgnoreCase)))
                {
                    if (Config(relative) || !relative.StartsWith("mods/", StringComparison.OrdinalIgnoreCase))
                        changes.Add(new(modifiedPath, "保留本地文件或修改"));
                    else { conflict = true; changes.Add(new(modifiedPath, "冲突：本地模组与原版本不同")); }
                    continue;
                }
                changes.Add(new(modifiedPath, actual is null ? "新增" : wanted is null ? "移除" : "替换"));
                writes.Add(new(modifiedPath, actual, wanted?.Sha256, wanted is null ? null : SafePackPath(staged, relative)));
            }
            if (File.Exists(SafePath(staged, WonderInstanceConfigurationStore.FileName)))
            {
                foreach (var folder in new[] { "versions", "libraries", "assets", "runtime" })
                {
                    var directory = SafePath(staged, folder);
                    if (!Directory.Exists(directory)) continue;
                    foreach (var path in Directory.EnumerateFiles(directory, "*", SearchOption.AllDirectories))
                    {
                        ct.ThrowIfCancellationRequested();
                        var relative = Relative(staged, path);
                        var existing = await ContentHash(SafePath(root, relative), ct);
                        var desired = await ContentHash(SafePath(staged, relative), ct);
                        if (existing == desired) continue;
                        if (existing is not null) { conflict = true; changes.Add(new(relative, "冲突：现有运行文件与新版不同")); continue; }
                        writes.Add(new(relative, null, desired, path));
                        changes.Add(new(relative, "新增运行文件"));
                    }
                }
                var config = WonderInstanceConfigurationStore.FileName;
                writes.Add(new(config, settingsBefore, await ContentHash(SafePath(staged, config), ct), SafePath(staged, config)));
                changes.Add(new(config, $"切换 Minecraft {incoming.Minecraft} · {incoming.Loader} {incoming.LoaderVersion}"));
            }
            var receipt = SafePath(staged, receiptPath);
            writes.Add(new(receiptPath, receiptBefore, await ContentHash(receipt, ct), receipt));
            if (writes.Select(change => change.Path).Distinct(WonderPath.Comparer).Count() != writes.Count)
                throw new InvalidDataException("更新清单包含重复的启用或禁用文件路径。");
            return new UpdatePlan(temporary, this) { InstanceId = instance.Id, GameDirectory = root, OldVersion = current.Version, NewVersion = incoming.Version,
                PreviousPackName = current.Title, Changes = changes, Writes = writes, CanApply = !conflict, Head = head };
        }
        catch { Directory.Delete(temporary, true); throw; }
    }

    private async Task<ResourceReceipt?> HistoricalPackReceipt(GameInstance instance, ResourceInstallRequest installed, ResourceProject selected,
        DownloadOptions options, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        if (installed.Project.Id != selected.Id || installed.Project.Provider != selected.Provider || installed.Project.Kind != DownloadResourceKind.Modpack ||
            !WonderPath.Comparer.Equals(Path.GetFullPath(Path.Combine(installed.TargetDirectory, ".minecraft")), EffectiveRoot(instance))) return null;
        var marker = SafePath(installed.TargetDirectory, ".wonder-complete.json");
        if (!File.Exists(marker)) return null;
        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(installed))));
        var completed = LocalFiles.Json(marker);
        if (!completed.TryGetProperty("fingerprint", out var fingerprint) || fingerprint.ValueKind != JsonValueKind.String || fingerprint.GetString() != hash) return null;
        progress?.Report(new("正在从原始发布版本核实旧整合包清单…"));
        var temporary = Directory.CreateTempSubdirectory("Wonder-previous-release-").FullName;
        try
        {
            var previous = installed with { TargetDirectory = Path.Combine(temporary, "original"), InstallInCollection = false };
            var root = installed.Project.Provider == ResourceProvider.CurseForge ? await InstallCurseForgeModpack(previous, options, progress, ct, instance, true)
                : await InstallModpack(previous, options, progress, ct, instance, true);
            return await ReadReceipt(SafePath(root, ReceiptPath(selected)), ct);
        }
        finally { Directory.Delete(temporary, true); }
    }

    private static async Task<HashSet<string>> OtherResourceFiles(string root, string selected, CancellationToken ct)
    {
        var shared = new HashSet<string>(WonderPath.Comparer);
        var directory = SafePath(root, UpdateDirectory);
        if (!Directory.Exists(directory)) return shared;
        foreach (var path in Directory.EnumerateFiles(directory, "*.json"))
        {
            var relative = Relative(root, path);
            if (WonderPath.Comparer.Equals(relative, selected)) continue;
            var receipt = await ReadReceipt(SafePath(root, relative), ct);
            if (receipt is not null) shared.UnionWith(receipt.Files.Select(item => item.Path));
        }
        return shared;
    }

    private static async Task<ResourceReceipt?> IdentifyInstalledMod(string root, ResourceProject project, IReadOnlyList<ResourceVersion> versions, CancellationToken ct)
    {
        foreach (var version in versions.Where(version => version.ProjectId == project.Id))
        {
            if (version.Files.Count == 0) continue;
            var matched = new List<OwnedFile>();
            foreach (var file in version.Files)
            {
                var relative = "mods/" + StrictSegment(file.Destination);
                var path = SafePackPath(root, relative);
                if (!File.Exists(path)) path = SafePackPath(root, relative + ".disabled");
                if (!File.Exists(path) || !await MatchesHash(file with { Destination = path }, ct)) break;
                matched.Add(new(relative, (await ContentHash(path, ct))!, project.Id));
            }
            if (matched.Count == version.Files.Count)
                return new(project.Provider, project.Id, version.VersionNumber, version.Id, project.Title, "", "", null, null, matched);
        }
        return null;
    }
}
