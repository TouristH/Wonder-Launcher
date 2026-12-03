// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.IO.Compression;
using System.Text.Json;
using Wonder.Core;
using static Wonder.Infrastructure.LocalFiles;

namespace Wonder.Infrastructure;

public sealed partial class MinecraftDownloadCatalog
{
    private const string MissingDataPackZip = "此版本没有发布可安装到世界的数据包 ZIP。";

    public Task<ResourceSearchResult> SearchResourcesAsync(DownloadResourceKind kind, string query, string? minecraftVersion, string? loader, int offset, DownloadOptions options, CancellationToken ct = default) =>
        SearchResourcesAsync(ResourceProvider.Modrinth, kind, query, minecraftVersion, loader, offset, options, ct);

    public Task<ResourceSearchResult> SearchResourcesAsync(ResourceProvider provider, DownloadResourceKind kind, string query, string? minecraftVersion, string? loader, int offset, DownloadOptions options, CancellationToken ct = default) =>
        SearchResourcesAsync(provider, kind, query, minecraftVersion, loader, null, offset, options, ct);

    public async Task<ResourceSearchResult> SearchResourcesAsync(ResourceProvider provider, DownloadResourceKind kind, string query, string? minecraftVersion, string? loader, string? categoryId, int offset, DownloadOptions options, CancellationToken ct = default)
    {
        options.Validate();
        if (!Enum.IsDefined(provider) || !Enum.IsDefined(kind) || offset < 0 || offset > 1_000_000) throw new ArgumentException("资源平台、搜索类型或页码无效。");
        if (provider == ResourceProvider.CurseForge) return await SearchCurseForgeAsync(kind, query, minecraftVersion, loader, categoryId, offset, ct);
        var type = ResourceType(kind);
        // v2 reports mixed-format projects as mods. Match both project membership and a data-pack release for the requested game version.
        var facets = new List<string[]> { new[] { kind == DownloadResourceKind.DataPack ? "all_project_types:datapack" : "project_type:" + type } };
        if (kind == DownloadResourceKind.DataPack) facets.Add(["categories:datapack"]);
        if (!string.IsNullOrWhiteSpace(minecraftVersion)) facets.Add(["versions:" + minecraftVersion]);
        if (!string.IsNullOrWhiteSpace(loader) && loader != "vanilla" && kind is not (DownloadResourceKind.ResourcePack or DownloadResourceKind.DataPack))
            facets.Add(["categories:" + loader]);
        if (!string.IsNullOrWhiteSpace(categoryId)) facets.Add(["categories:" + categoryId]);
        var json = await GetJson($"{Modrinth}/search?query={Escape(query)}&facets={Escape(JsonSerializer.Serialize(facets))}&limit=20&offset={offset}&index=relevance", options, ct);
        return new(json.Get("hits").Items().Select(x =>
        {
            var id = x.Get("project_id").Text() ?? throw new InvalidDataException("资源缺少 ID。");
            return new ResourceProject(id, x.Get("title").Text() ?? "", x.Get("description").Text() ?? "", kind, x.Get("icon_url").Text(), Long(x.Get("downloads")) ?? 0)
            {
                Author = x.Get("author").Text(),
                PageUrl = ResourcePage(kind, x.Get("slug").Text() ?? id)
            };
        }).ToArray(), json.Get("total_hits").Number() ?? 0, offset);
    }

    public async Task<ResourceProject> GetResourceProjectAsync(ResourceProject project, DownloadOptions options, CancellationToken ct = default)
    {
        if (!Enum.IsDefined(project.Provider)) throw new ArgumentException("资源平台无效。");
        if (project.Provider == ResourceProvider.CurseForge) return await GetCurseForgeProjectAsync(project, ct);
        var endpoint = $"{Modrinth}/project/{Escape(project.Id)}";
        var projectTask = GetJson(endpoint, options, ct);
        var teamTask = GetJson(endpoint + "/members", options, ct);
        await Task.WhenAll(projectTask, teamTask).ConfigureAwait(false);
        var data = await projectTask.ConfigureAwait(false);
        var team = await teamTask.ConfigureAwait(false);
        var authors = team.Items()
            .OrderByDescending(member => member.Get("is_owner").Boolean() == true || string.Equals(member.Get("role").Text(), "owner", StringComparison.OrdinalIgnoreCase))
            .Select(member => member.Get("user").Get("username").Text())
            .Where(name => !string.IsNullOrWhiteSpace(name)).Distinct(StringComparer.OrdinalIgnoreCase).Take(8).ToArray();
        return project with
        {
            Title = data.Get("title").Text() ?? project.Title,
            Description = data.Get("description").Text() ?? project.Description,
            IconUrl = data.Get("icon_url").Text() ?? project.IconUrl,
            Downloads = Long(data.Get("downloads")) ?? project.Downloads,
            Author = authors.Length > 0 ? string.Join("、", authors) : project.Author,
            PageUrl = ResourcePage(project.Kind, data.Get("slug").Text() ?? project.Id)
        };
    }

    private static string ResourceType(DownloadResourceKind kind) => kind switch
    {
        DownloadResourceKind.Mod => "mod", DownloadResourceKind.Modpack => "modpack", DownloadResourceKind.ResourcePack => "resourcepack",
        DownloadResourceKind.Shader => "shader", DownloadResourceKind.DataPack => "datapack", _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    private static string ResourcePage(DownloadResourceKind kind, string slug) => $"https://modrinth.com/{ResourceType(kind)}/{Escape(slug)}";

    public Task<IReadOnlyList<ResourceVersion>> GetResourceVersionsAsync(string projectId, string? minecraftVersion, string? loader, DownloadOptions options, CancellationToken ct = default) =>
        GetResourceVersionsAsync(ResourceProvider.Modrinth, projectId, minecraftVersion, loader, options, ct);

    public Task<IReadOnlyList<ResourceVersion>> GetResourceVersionsAsync(ResourceProject project, string? minecraftVersion, string? loader, DownloadOptions options, CancellationToken ct = default) =>
        GetResourceVersions(project.Provider, project.Id, minecraftVersion, project.VersionLoader(loader), project.Kind, options, ct);

    public Task<IReadOnlyList<ResourceVersion>> GetResourceVersionsAsync(ResourceProvider provider, string projectId, string? minecraftVersion, string? loader, DownloadOptions options, CancellationToken ct = default) =>
        GetResourceVersions(provider, projectId, minecraftVersion, loader, loader == "datapack" ? DownloadResourceKind.DataPack : null, options, ct);

    private async Task<IReadOnlyList<ResourceVersion>> GetResourceVersions(ResourceProvider provider, string projectId, string? minecraftVersion,
        string? loader, DownloadResourceKind? kind, DownloadOptions options, CancellationToken ct)
    {
        if (!Enum.IsDefined(provider)) throw new ArgumentException("资源平台无效。");
        if (provider == ResourceProvider.CurseForge) return await GetCurseForgeVersionsAsync(projectId, minecraftVersion, loader, ct);
        var query = new List<string> { "include_changelog=false" };
        if (!string.IsNullOrWhiteSpace(minecraftVersion)) query.Add("game_versions=" + Escape(JsonSerializer.Serialize(new[] { minecraftVersion })));
        if (!string.IsNullOrWhiteSpace(loader) && loader != "vanilla") query.Add("loaders=" + Escape(JsonSerializer.Serialize(new[] { loader })));
        var json = await GetJson($"{Modrinth}/project/{Escape(projectId)}/version?{string.Join('&', query)}", options, ct);
        var releases = json.Items();
        if (kind == DownloadResourceKind.DataPack)
            releases = releases.Where(version => version.Get("loaders").Items().Any(tag => tag.Text() == "datapack"));
        if (kind == DownloadResourceKind.Mod)
            releases = releases.Where(version => !version.Get("loaders").Items().Any() || version.Get("loaders").Items().Any(tag => tag.Text() != "datapack"));
        return releases.Select(version => ParseResourceVersion(version, kind)).ToArray();
    }

    private static ResourceVersion ParseResourceVersion(JsonElement value, DownloadResourceKind? kind)
    {
        var allFiles = value.Get("files").Items().ToArray();
        var loaders = value.Get("loaders").Items().Select(tag => tag.Text() ?? "").ToArray();
        var dataPack = kind == DownloadResourceKind.DataPack;
        var mixedMod = kind == DownloadResourceKind.Mod && loaders.Contains("datapack");
        if (dataPack || mixedMod)
        {
            var extension = dataPack ? ".zip" : ".jar";
            allFiles = allFiles.Where(file => file.Get("filename").Text()?.EndsWith(extension, StringComparison.OrdinalIgnoreCase) == true &&
                file.Get("file_type").Text() is null).ToArray();
            loaders = dataPack ? ["datapack"] : loaders.Where(tag => tag != "datapack").ToArray();
        }
        var selected = allFiles.Where(x => x.Get("primary").Boolean() == true).ToArray();
        if (selected.Length == 0) selected = allFiles.Take(1).ToArray();
        return new ResourceVersion(value.Get("id").Text() ?? "", value.Get("project_id").Text() ?? "", value.Get("name").Text() ?? "", value.Get("version_number").Text() ?? "",
            value.Get("game_versions").Items().Select(x => x.Text() ?? "").ToArray(), loaders,
            selected.Select(x => new DownloadFile(RequiredUrl(x.Get("url").Text(), "cdn.modrinth.com"), StrictSegment(x.Get("filename").Text() ?? ""),
                x.Get("hashes").Get("sha512").Text() ?? x.Get("hashes").Get("sha1").Text(), x.Get("hashes").Get("sha512").Text() is not null ? "SHA512" : "SHA1", Long(x.Get("size")))).ToArray(),
            value.Get("dependencies").Items().Select(x => new ResourceDependency(x.Get("project_id").Text(), x.Get("version_id").Text(), x.Get("dependency_type").Text() ?? "")).ToArray())
        {
            DownloadUnavailableReason = selected.Length == 0 ? kind switch
            {
                DownloadResourceKind.DataPack => MissingDataPackZip,
                DownloadResourceKind.Mod when mixedMod => "此版本没有发布模组 JAR。",
                _ => null
            } : null,
            ReleaseType = value.Get("version_type").Text(),
            PublishedAt = DateTimeOffset.TryParse(value.Get("date_published").Text(), System.Globalization.CultureInfo.InvariantCulture, out var published) ? published : null
        };
    }

    public async Task<string> InstallResourceAsync(ResourceInstallRequest request, DownloadOptions options, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        options.Validate();
        var provider = request.Project.Provider;
        if (!Enum.IsDefined(provider)) throw new ArgumentException("资源平台无效。");
        if (request.Project.Id != request.Version.ProjectId) throw new InvalidDataException("资源版本不属于所选项目。");
        if (request.LocalArchivePath is null) EnsureDownloadable(request.Version, provider);
        else if (request.DownloadOnly || request.Project.Kind != DownloadResourceKind.Modpack)
            throw new InvalidDataException("本地整合包只支持安装到新实例。");
        if (request.DownloadOnly) return await DownloadResourceFilesAsync(request, options, progress, ct);
        if (request.Project.Kind == DownloadResourceKind.Modpack)
            return provider == ResourceProvider.CurseForge ? await InstallCurseForgeModpack(request, options, progress, ct) : await InstallModpack(request, options, progress, ct);
        var steps = new InstallSteps(progress, 2);
        steps.Begin("检查版本与依赖");
        if (!Path.IsPathFullyQualified(request.TargetDirectory) || !Directory.Exists(request.TargetDirectory)) throw new DirectoryNotFoundException("请先选择已存在的实例游戏目录。");
        if (OperatingSystem.IsLinux() && request.DataPackWorld is { FileSystemIdentity: null } legacy)
        {
            // Earlier journals only stored the timestamp. Bind a verified legacy target for the remainder of this install.
            _ = DataPackDirectory(request, out var identity);
            request = request with { DataPackWorld = legacy with { FileSystemIdentity = identity } };
        }
        string Folder(DownloadResourceKind kind) => kind == DownloadResourceKind.DataPack ? DataPackDirectory(request) : ResourceDirectory(kind);
        var resultDirectory = SafePath(request.TargetDirectory, Folder(request.Project.Kind));
        if (request.Project.Kind == DownloadResourceKind.Mod &&
            await ReadReceipt(SafePath(request.TargetDirectory, ReceiptPath(request.Project)), ct) is { } installed && installed.VersionId != request.Version.Id)
            throw new IOException("该模组已有安装记录，请使用「更新已有实例」预览版本变更。");
        var files = new Dictionary<string, DownloadFile>(WonderPath.Comparer); var visited = new HashSet<string>(); var projects = new Dictionary<string, string>();
        var owners = new Dictionary<string, string>(WonderPath.Comparer);
        var worldFiles = new HashSet<string>(WonderPath.Comparer);
        async Task Resolve(ResourceVersion version, DownloadResourceKind kind)
        {
            ct.ThrowIfCancellationRequested();
            if (!visited.Add(version.Id)) return;
            if (visited.Count > 128) throw new InvalidDataException("资源依赖层级过多。");
            if (projects.TryGetValue(version.ProjectId, out var prior) && prior != version.Id) throw new InvalidDataException("所选资源需要互相冲突的依赖版本。");
            projects[version.ProjectId] = version.Id;
            if (!string.IsNullOrWhiteSpace(request.MinecraftVersion) && !version.GameVersions.Contains(request.MinecraftVersion)) throw new InvalidDataException("资源版本不兼容所选 Minecraft 版本。");
            if (kind == DownloadResourceKind.Mod && (string.IsNullOrWhiteSpace(request.Loader) || request.Loader == "vanilla" || !version.Loaders.Contains(request.Loader)))
                throw new InvalidDataException("模组需要兼容的已安装加载器，请选择 Fabric、Quilt、Forge 或 NeoForge 实例。");
            if (kind == DownloadResourceKind.DataPack && (string.IsNullOrWhiteSpace(request.MinecraftVersion) ||
                provider == ResourceProvider.Modrinth && !version.Loaders.Contains("datapack", StringComparer.OrdinalIgnoreCase)))
                throw new InvalidDataException("发布文件与所选实例的数据包类型或 Minecraft 版本不匹配。");
            EnsureDownloadable(version, provider);
            foreach (var dependency in version.Dependencies.Where(x => x.Type == "required"))
            {
                var (resolved, dependencyKind) = await ResolveResourceDependency(dependency, provider, request, options, ct);
                await Resolve(resolved, dependencyKind);
            }
            var folder = Folder(kind);
            foreach (var file in version.Files)
            {
                var destination = SafePath(request.TargetDirectory, folder + "/" + StrictSegment(file.Destination));
                if (kind == DownloadResourceKind.DataPack)
                {
                    if (!file.Destination.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Java 版世界需要 ZIP 格式的数据包：" + file.Destination);
                    worldFiles.Add(destination);
                }
                var download = file with { Destination = destination };
                if (files.TryGetValue(destination, out var old) && old.Url != file.Url) throw new InvalidDataException("依赖文件名冲突：" + file.Destination);
                files[destination] = download;
                owners[destination] = version.ProjectId;
            }
        }
        await Resolve(request.Version, request.Project.Kind);
        // Existing resource files belong to the player. Only an identical hash permits reuse.
        foreach (var file in files.Values)
            if (File.Exists(file.Destination) && !await MatchesHash(file, ct)) throw new IOException("目标已存在不同文件，未覆盖：" + Path.GetFileName(file.Destination));
        var transfer = steps.Begin("下载并校验资源");
        if (worldFiles.Count > 0) await InstallDataPackFiles(request, files.Values, worldFiles, options, transfer, ct);
        else await engine.DownloadManyAsync(files.Values.ToArray(), options, transfer, ct);
        if (request.Project.Kind == DownloadResourceKind.Mod)
            await RecordResource(request.TargetDirectory, request, owners.Select(pair => (pair.Key, (string?)pair.Value)), request.MinecraftVersion, request.Loader, null, ct);
        return resultDirectory;
    }

    private async Task<(ResourceVersion Version, DownloadResourceKind Kind)> ResolveResourceDependency(ResourceDependency dependency, ResourceProvider provider,
        ResourceInstallRequest request, DownloadOptions options, CancellationToken ct)
    {
        if (provider == ResourceProvider.CurseForge && dependency.ProjectId is { } curseForgeId)
        {
            var project = await GetCurseForgeProjectDataAsync(curseForgeId, ct);
            var dependencyKind = CurseForgeProjectKind(project.Get("classId").Number());
            if (dependencyKind == DownloadResourceKind.Modpack) throw new InvalidDataException("必需依赖是整合包，无法安装到现有实例。");
            if (dependency.VersionId is { } pinned)
                return (await GetCurseForgeVersionAsync(project, pinned, ct), dependencyKind);
            var versions = await GetCurseForgeVersionsAsync(project, request.MinecraftVersion,
                dependencyKind == DownloadResourceKind.Mod ? request.Loader : null, ct);
            var version = versions.FirstOrDefault(candidate => candidate.Files.Count > 0) ?? versions.FirstOrDefault();
            return (version ?? throw new InvalidDataException("必需依赖没有兼容版本：" + curseForgeId), dependencyKind);
        }
        if (provider == ResourceProvider.Modrinth)
        {
            var pinned = dependency.VersionId is { } versionId
                ? await GetJson($"{Modrinth}/version/{Escape(versionId)}", options, ct) : default;
            var pinnedProject = pinned.Get("project_id").Text();
            var projectId = pinnedProject ?? dependency.ProjectId;
            if (string.IsNullOrWhiteSpace(projectId)) throw new InvalidDataException("必需依赖缺少项目或版本 ID。");
            if (pinned.ValueKind != JsonValueKind.Undefined && dependency.ProjectId is { } expectedProject && expectedProject != pinnedProject)
                throw new InvalidDataException("必需依赖版本不属于指定项目。");
            var project = await GetJson($"{Modrinth}/project/{Escape(projectId)}", options, ct);
            var loaders = (pinned.ValueKind == JsonValueKind.Undefined ? project : pinned).Get("loaders").Items().Select(item => item.Text()).ToArray();
            var dependencyKind = project.Get("project_type").Text() switch
            {
                "datapack" => DownloadResourceKind.DataPack,
                "mod" when loaders.Contains("datapack") && (request.DataPackWorld is not null || loaders.Length == 1) => DownloadResourceKind.DataPack,
                "mod" => DownloadResourceKind.Mod,
                "resourcepack" => DownloadResourceKind.ResourcePack,
                "shader" => DownloadResourceKind.Shader,
                _ => throw new InvalidDataException("必需依赖的资源类型不能安装到现有实例。")
            };
            if (pinned.ValueKind != JsonValueKind.Undefined) return (ParseResourceVersion(pinned, dependencyKind), dependencyKind);
            var versions = await GetResourceVersionsAsync(new ResourceProject(projectId, "", "", dependencyKind), request.MinecraftVersion,
                dependencyKind == DownloadResourceKind.Mod ? request.Loader : null, options, ct);
            return (versions.FirstOrDefault(candidate => candidate.Files.Count != 0) ?? versions.FirstOrDefault() ??
                throw new InvalidDataException("必需依赖没有兼容版本：" + projectId), dependencyKind);
        }
        throw new InvalidDataException("必需依赖缺少项目或版本 ID。");
    }

    private static void EnsureDownloadable(ResourceVersion version, ResourceProvider provider)
    {
        if (version.Files.Count == 0)
            throw new InvalidDataException(version.DownloadUnavailableReason ?? "资源版本没有可下载的文件。");
        foreach (var file in version.Files)
        {
            DownloadEngine.ValidateHash(file);
            var uri = DownloadSourceResolver.RequireUrl(file.Url);
            if (provider == ResourceProvider.Modrinth ? uri.IdnHost != "cdn.modrinth.com" : !DownloadSourceResolver.IsCurseForgeCdn(uri.IdnHost))
                throw new InvalidDataException("资源文件的下载主机与来源平台不匹配。");
        }
    }

    private static string ResourceDirectory(DownloadResourceKind kind) => kind switch
    {
        DownloadResourceKind.Mod => "mods",
        DownloadResourceKind.ResourcePack => "resourcepacks",
        DownloadResourceKind.Shader => "shaderpacks",
        _ => throw new InvalidDataException("资源类型不能安装到现有实例。")
    };

    private async Task<string> DownloadResourceFilesAsync(ResourceInstallRequest request, DownloadOptions options, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        if (!Path.IsPathFullyQualified(request.TargetDirectory)) throw new ArgumentException("请选择完整的下载目录。");
        var steps = new InstallSteps(progress, 2);
        steps.Begin("检查下载文件与目录");
        var root = Path.GetFullPath(request.TargetDirectory);
        var files = request.Version.Files.Select(file => file with { Destination = SafePath(root, StrictSegment(file.Destination)) }).ToArray();
        if (files.Select(x => x.Destination).Distinct(WonderPath.Comparer).Count() != files.Length)
            throw new InvalidDataException("下载文件重名。");
        foreach (var file in files)
            if (File.Exists(file.Destination) && !await MatchesHash(file, ct))
                throw new IOException("目标已存在不同文件，未覆盖：" + Path.GetFileName(file.Destination));
        await engine.DownloadManyAsync(files, options, steps.Begin("下载并校验原始文件"), ct);
        return root;
    }

    private async Task<string> InstallModpack(ResourceInstallRequest request, DownloadOptions options, IProgress<DownloadProgress>? progress, CancellationToken ct,
        GameInstance? updating = null, bool contentOnly = false)
    {
        ValidateInstallCollection(request.TargetDirectory, request.InstallInCollection);
        var transaction = PrepareInstall(request.TargetDirectory, request);
        if (transaction.Completed is { } complete) return complete;
        var steps = new InstallSteps(progress, 9);
        var archivePath = Path.Combine(transaction.Stage, "pack.mrpack");
        var archiveFingerprints = await PreparePackArchive(request, archivePath, ".mrpack", options, steps.Begin("读取整合包文件"), ct);
        using var archive = ZipFile.OpenRead(archivePath);
        var index = await ReadModrinthIndex(archive, ct);
        var (minecraft, packLoader, packLoaderVersion) = ReadModrinthDependencies(index);
        var root = SafePath(transaction.Stage, ".minecraft"); Directory.CreateDirectory(root);
        var downloads = new List<DownloadFile>();
        var optional = request.LocalOptionalFiles?.ToHashSet(StringComparer.Ordinal);
        foreach (var item in index.Get("files").Items())
        {
            if (item.Get("env").Get("client").Text() == "unsupported") continue;
            if (item.Get("env").Get("client").Text() == "optional" && optional is not null && !optional.Contains(item.Get("path").Text() ?? "")) continue;
            var path = SafePackPath(root, item.Get("path").Text() ?? "");
            var hash = item.Get("hashes").Get("sha512").Text() ?? item.Get("hashes").Get("sha1").Text() ?? throw new InvalidDataException("整合包文件缺少哈希。");
            downloads.Add(new(RequiredUrl(item.Get("downloads").Items().FirstOrDefault().Text(),
                "cdn.modrinth.com", "github.com", "raw.githubusercontent.com", "gitlab.com"), path, hash,
                item.Get("hashes").Get("sha512").Text() is null ? "SHA1" : "SHA512", Long(item.Get("fileSize"))));
        }
        if (downloads.Select(x => x.Destination).Distinct(WonderPath.Comparer).Count() != downloads.Count) throw new InvalidDataException("整合包包含重复文件路径。");
        var installRuntime = !contentOnly && (updating is null || !MatchesPackRuntime(updating, minecraft, packLoader, packLoaderVersion));
        var version = installRuntime ? await InstallGameContent(new(minecraft, request.InstanceName ?? request.Project.Title, request.TargetDirectory, packLoader, packLoaderVersion, request.JavaPath), root, options, steps, ct) : updating!.VersionId;
        await engine.DownloadManyAsync(downloads, options, steps.Begin("下载整合包内容"), ct);
        steps.Begin("解压客户端配置");
        var remainingBytes = 8L * 1024 * 1024 * 1024;
        var count = 0;
        var packPaths = downloads.Select(file => file.Destination).ToList();
        foreach (var prefix in new[] { "overrides/", "client-overrides/" })
            foreach (var entry in archive.Entries.Where(x => x.FullName.StartsWith(prefix, StringComparison.Ordinal)))
            {
                ct.ThrowIfCancellationRequested();
                if (entry.FullName.EndsWith('/')) continue;
                if (++count > 50_000 || entry.Length > remainingBytes) throw new InvalidDataException("整合包解压大小超出限制。");
                remainingBytes -= entry.Length;
                if (((entry.ExternalAttributes >> 16) & 0xf000) == 0xa000) throw new InvalidDataException("整合包不允许符号链接。");
                var target = SafePackPath(root, entry.FullName[prefix.Length..]);
                await ArchiveEntryContent.ExtractAsync(entry, target, ct);
                packPaths.Add(target);
            }
        archive.Dispose(); File.Delete(archivePath);
        await RecordInstalledPackAsync(root, request, packPaths, minecraft, packLoader, packLoaderVersion, ct, archiveFingerprints);
        if (updating is not null) return FinishStagedPack(root, updating, version, installRuntime);
        steps.Begin("保存并登记实例");
        return CompleteInstall(transaction.Stage, request.TargetDirectory, version, ct, request.InstallInCollection);
    }

    private static string SafePackPath(string root, string relative)
    {
        var path = SafePath(root, relative);
        if (new[] { "versions", "libraries", "assets", "runtime", "installer", "wonder.instance.json", UpdateDirectory }.Contains(relative.Split('/')[0], StringComparer.OrdinalIgnoreCase) || relative.StartsWith("launcher_profiles", StringComparison.OrdinalIgnoreCase))
            throw new InvalidDataException("整合包不能替换启动器管理的游戏文件。");
        return path;
    }
    private static async Task<bool> MatchesHash(DownloadFile file, CancellationToken ct)
    {
        if (file.Hash is null) return false;
        using var hash = System.Security.Cryptography.IncrementalHash.CreateHash(new(file.HashAlgorithm));
        await using var input = File.OpenRead(file.Destination); var buffer = new byte[65536]; int count;
        while ((count = await input.ReadAsync(buffer, ct)) > 0) hash.AppendData(buffer, 0, count);
        return Convert.ToHexString(hash.GetHashAndReset()).Equals(file.Hash, StringComparison.OrdinalIgnoreCase);
    }
}
