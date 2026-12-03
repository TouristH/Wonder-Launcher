// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.Text;
using System.Text.Json;
using Wonder.Application;
using Wonder.Core;
using static Wonder.Infrastructure.LocalFiles;

namespace Wonder.Infrastructure;

public sealed partial class MinecraftDownloadCatalog : IInstanceRepair
{
    public async Task<InstanceRepairResult> RepairAsync(GameInstance instance, DownloadOptions options,
        IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        instance.Validate();
        options.Validate();
        ct.ThrowIfCancellationRequested();
        var root = instance.RootDirectory;
        if (!Directory.Exists(root)) throw new DirectoryNotFoundException("实例根目录不存在：" + root);
        var version = StrictSegment(NonEmpty(instance.GameVersion) ?? instance.VersionId);
        var canonical = SafePath(root, $"versions/{version}/{version}.json");
        var prism = instance.Source is InstanceSource.Prism or InstanceSource.MultiMc;
        var notes = new List<string>();
        var probe = javaProbe ?? JavaRuntime.Probe;
        JsonElement metadata;
        progress?.Report(new("核对 Minecraft 官方版本清单"));
        try
        {
            var versions = await GetMinecraftVersionsAsync(options, ct);
            var entry = versions.FirstOrDefault(v => v.Id == version)
                ?? throw new InvalidDataException($"官方清单中找不到 Minecraft {version}。请确认实例版本或通过来源启动器修复。");
            if (entry.Sha1 is not { Length: 40 } digest || !digest.All(char.IsAsciiHexDigit))
                throw new InvalidDataException("官方版本清单缺少有效的版本描述校验值。");
            metadata = await GetJson(entry.Url, options, ct, digest);
            if (metadata.Get("id").Text() != version || metadata.Get("mainClass").Text() is null)
                throw new InvalidDataException("官方版本描述与实例的 Minecraft 版本不符。");
            if (!prism)
            {
                var profileNote = await RestoreOfficialProfile(canonical, metadata, ct);
                if (profileNote is not null) notes.Add(profileNote);
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutException)
        {
            return await CheckOffline(instance, options, progress, probe, ct);
        }

        bool needsAttention = false;
        var loaderProfiles = new List<JsonElement>();
        foreach (var loader in instance.ModLoaders.Where(l => l.Name is "Fabric" or "Quilt"))
        {
            var kind = loader.Name.ToLowerInvariant();
            var url = $"{LoaderHost(kind)}/v{(kind == "fabric" ? 2 : 3)}/versions/loader/{Escape(version)}/{Escape(StrictSegment(loader.Version))}/profile/json";
            JsonElement profile;
            try { profile = await GetJson(url, options, ct); }
            catch (Exception ex) when (ex is HttpRequestException or TimeoutException)
            {
                needsAttention = true;
                notes.Add($"无法核对 {loader.Name} 的官方配置，已继续检查本机已登记的依赖：" + ex.Message);
                continue;
            }
            if (profile.Get("inheritsFrom").Text() != version || profile.Get("mainClass").Text() is null)
                throw new InvalidDataException($"{loader.Name} 版本描述与实例不符。");
            var profileId = StrictSegment(profile.Get("id").Text() ?? "");
            loaderProfiles.Add(profile);
            if (!prism && profileId == instance.VersionId)
            {
                var path = SafePath(root, $"versions/{profileId}/{profileId}.json");
                if (!File.Exists(path)) await WriteMissingProfile(path, profile, ct);
            }
        }

        IReadOnlyList<JsonElement> documents;
        try { documents = LocalGameLauncher.ReadVersionDocuments(instance, ct); }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException)
        {
            notes.Add("来源启动器的版本或加载器描述需要手动恢复：" + ex.Message);
            needsAttention = true;
            documents = [metadata];
        }

        progress?.Report(new("检查客户端 JAR"));
        var client = metadata.Get("downloads").Get("client");
        var clientPath = prism ? SafePath(root, "libraries/" + LaunchArguments.Maven($"com.mojang:minecraft:{version}:client"))
            : SafePath(root, $"versions/{version}/{version}.jar");
        var localClient = LocalGameLauncher.SelectedClient(instance, documents);
        var (clientAlgorithm, localHash) = LocalGameLauncher.StrongestHash(localClient.Descriptor);
        var differentPayload = DiffersFromOfficialDigest(localHash, clientAlgorithm.Name!, client);
        var unverifiedCustomClient = localHash is null && File.Exists(clientPath) &&
            WonderPath.Comparer.Equals(clientPath, localClient.Path);
        if (!unverifiedCustomClient && (localClient.Path is null || !WonderPath.Comparer.Equals(clientPath, localClient.Path) || !differentPayload))
            await engine.DownloadAsync(Descriptor(client, clientPath, MojangPayloadHosts), options, progress, ct);
        if (unverifiedCustomClient && !await MatchesHash(Descriptor(client, clientPath, MojangPayloadHosts), ct))
        {
            needsAttention = true;
            notes.Add("当前主 JAR 与官方文件不同，来源版本描述未给出可核实的摘要。已保留本地文件：" + clientPath);
        }
        if (localClient.Path is not null && !File.Exists(localClient.Path))
        {
            // An imported profile may use a renamed client or an independently patched JAR.
            if (!prism && localHash is not null && !differentPayload)
            {
                var relative = Path.GetRelativePath(root, localClient.Path).Replace(Path.DirectorySeparatorChar, '/');
                await engine.DownloadAsync(Descriptor(client, SafePath(root, relative), MojangPayloadHosts), options, progress, ct);
            }
            else { needsAttention = true; notes.Add("自定义客户端 JAR 需要通过来源启动器恢复：" + localClient.Path); }
        }
        else if (differentPayload && localClient.Path is { } customClient && HashedFile(localClient.Descriptor, "", customClient) is { } expectedClient &&
            !await MatchesHash(expectedClient, ct))
        {
            needsAttention = true;
            notes.Add("自定义客户端 JAR 与来源版本描述的校验值不符，请从原整合包恢复：" + customClient);
        }
        else if (prism && localClient.Path is null && !needsAttention)
        {
            needsAttention = true;
            notes.Add("Prism/MultiMC 组件描述没有可用的 mainJar，请在来源启动器中补齐组件元数据。");
        }
        progress?.Report(new("检查资源索引、资源对象和日志配置"));
        var sourceIndex = documents.Aggregate((LocalGameLauncher.AssetIndexReference?)null, LocalGameLauncher.SelectAssetIndex);
        var officialIndex = metadata.Get("assetIndex");
        var customIndex = false;
        if (sourceIndex is not null && sourceIndex.Id == officialIndex.Get("id").Text())
        {
            var indexPath = SafePath(root, "assets/indexes/" + StrictSegment(sourceIndex.Id) + ".json");
            customIndex = DiffersFromOfficialDigest(sourceIndex.Hash, sourceIndex.Algorithm.Name!, officialIndex) ||
                sourceIndex.Hash is null && File.Exists(indexPath) && !await MatchesHash(Descriptor(officialIndex, indexPath, MojangIndexHosts), ct);
            if (customIndex && File.Exists(indexPath)) notes.Add("已保留来源资源索引，将按该索引核查资源对象：" + indexPath);
        }
        var logging = documents.Select(d => d.Get("logging").Get("client").Get("file")).LastOrDefault(log => log.ValueKind == JsonValueKind.Object);
        var officialLog = metadata.Get("logging").Get("client").Get("file");
        var customLog = false;
        if (logging.Get("id").Text() is { } sharedLogId && sharedLogId == officialLog.Get("id").Text())
        {
            var logPath = SafePath(root, "assets/log_configs/" + StrictSegment(sharedLogId));
            var (algorithm, digest) = LocalGameLauncher.StrongestHash(logging);
            customLog = DiffersFromOfficialDigest(digest, algorithm.Name!, officialLog) ||
                digest is null && File.Exists(logPath) && !await MatchesHash(Descriptor(officialLog, logPath, MojangPayloadHosts), ct);
            if (customLog && File.Exists(logPath)) notes.Add("已保留来源日志配置：" + logPath);
        }
        await InstallAssets(metadata, root, options, progress, ct, skipIndex: customIndex, skipLogging: customLog);
        if (logging.Get("id").Text() is { } logId && (customLog || logId != officialLog.Get("id").Text()))
        {
            var logPath = Under(instance.AssetsDirectory, "log_configs/" + StrictSegment(logId));
            if (!File.Exists(logPath) || HashedFile(logging, "", logPath) is { } expectedLog && !await MatchesHash(expectedLog, ct))
            {
                needsAttention = true;
                notes.Add("自定义日志配置缺失或校验不符；如需使用来源配置，请从原整合包恢复：" + logPath);
            }
        }
        if (sourceIndex is not null && (customIndex || sourceIndex.Id != officialIndex.Get("id").Text()))
        {
            try { await LocalGameLauncher.VerifyAssetsAsync(instance.AssetsDirectory, sourceIndex, null, ct); }
            catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
            {
                needsAttention = true;
                notes.Add("自定义资源索引或资源对象需要通过来源启动器恢复：" + ex.Message);
            }
        }

        progress?.Report(new("检查所需 Java"));
        var minimum = Math.Max(metadata.Get("javaVersion").Get("majorVersion").Number() ?? 0,
            documents.Max(d => d.Get("javaVersion").Get("majorVersion").Number() ?? 0));
        (JavaRuntime Runtime, bool ReplacedExplicit) java;
        try { java = await RepairJava(instance, metadata, documents, minimum, false, options, progress, probe, ct); }
        catch (Exception ex) when (ex is HttpRequestException or TimeoutException)
        {
            java = await RepairJava(instance, metadata, documents, minimum, true, options, progress, probe, ct);
            needsAttention = true;
            notes.Add("Java 可运行，但未能从 Mojang 核查运行时文件：" + ex.Message);
        }
        var suggestedJava = java.ReplacedExplicit ? java.Runtime.Executable : null;
        notes.Add($"Java {java.Runtime.MajorVersion}（{java.Runtime.Architecture}）：{java.Runtime.Executable}");

        progress?.Report(new("检查当前 Java 平台的依赖库"));
        var sourceLibraries = GameLibraryFile.Resolve(documents, java.Runtime.Architecture).ToLookup(
            file => file.NativeClassifier is null ? LocalGameLauncher.LibraryPath(instance, file.Library, file.Name)
                : Under(instance.LibraryDirectory, file.RelativePath), WonderPath.Comparer);
        // The effective profile can require different bytes at this exact shared Maven path.
        // Leave those files to the source-aware check below, including when they are missing.
        bool SourceOverrides(GameLibraryFile published, string path) => sourceLibraries[path].Any(source => HasConflictingLibraryHash(source, published));
        await InstallLibraries(metadata, root, java.Runtime.Architecture, options, progress, ct, skipLibrary: SourceOverrides);
        foreach (var profile in loaderProfiles)
            await InstallLibraries(profile, root, java.Runtime.Architecture, options, progress, ct, skipLibrary: SourceOverrides);

        var missing = new List<string>();
        var repairedLibraries = 0;
        foreach (var file in GameLibraryFile.Resolve(documents, java.Runtime.Architecture))
        {
            ct.ThrowIfCancellationRequested();
            var path = file.NativeClassifier is null
                ? LocalGameLauncher.LibraryPath(instance, file.Library, file.Name)
                : Under(instance.LibraryDirectory, file.RelativePath);
            var outcome = await CheckOrRepairSourceLibrary(instance, file, path, options, progress, ct);
            if (outcome == SourceLibraryOutcome.Repaired) repairedLibraries++;
            if (outcome == SourceLibraryOutcome.NeedsAttention) missing.Add(path);
        }
        if (repairedLibraries != 0) notes.Add($"已从发布方仓库校验并修复 {repairedLibraries} 个来源依赖。");
        if (missing.Count != 0)
        {
            needsAttention = true;
            notes.Add($"有 {missing.Count} 个来源专属依赖需要通过原加载器或整合包恢复：" + string.Join("、", missing.Take(5)));
        }
        notes.Add("已核查基础客户端、当前平台的依赖库、资源和日志配置。");
        return new InstanceRepairResult(suggestedJava, notes) { NeedsAttention = needsAttention };
    }

    private static bool DiffersFromOfficialDigest(string? digest, string algorithm, JsonElement official) =>
        digest is not null && !string.Equals(digest, official.Get(algorithm.ToLowerInvariant()).Text(), StringComparison.OrdinalIgnoreCase);

    private static bool HasConflictingLibraryHash(GameLibraryFile source, GameLibraryFile published)
    {
        var sourceLegacy = source.NativeClassifier is null ? source.Library : default;
        var (algorithm, digest) = LocalGameLauncher.StrongestHash(source.Descriptor);
        if (digest is null) (algorithm, digest) = LocalGameLauncher.StrongestHash(sourceLegacy);
        var accepted = digest is not null ? [digest] : sourceLegacy.Get("checksums").Items().Select(item => item.Text()).OfType<string>().ToArray();
        if (accepted.Length == 0) return false;

        var field = algorithm.Name!.ToLowerInvariant();
        var publishedLegacy = published.NativeClassifier is null ? published.Library : default;
        var candidate = NonEmpty(published.Descriptor.Get(field).Text()) ?? NonEmpty(publishedLegacy.Get(field).Text());
        if (candidate is null && field == "sha1")
            candidate = publishedLegacy.Get("checksums").Items().Select(item => item.Text())
                .FirstOrDefault(hash => hash is { Length: 40 } && hash.All(char.IsAsciiHexDigit));
        return candidate is null || !accepted.Contains(candidate, StringComparer.OrdinalIgnoreCase);
    }

    private static async Task<string?> RestoreOfficialProfile(string path, JsonElement metadata, CancellationToken ct)
    {
        if (!File.Exists(path))
        {
            await WriteMissingProfile(path, metadata, ct);
            return "已补齐官方基础版本描述：" + Path.GetFileName(path);
        }
        try
        {
            var local = Json(path);
            if (local.ValueKind == JsonValueKind.Object && local.EnumerateObject().Any()) return null;
        }
        catch (JsonException) { }

        // Keep the actual damaged bytes even if another process changed them before replacement.
        var suffix = Guid.NewGuid().ToString("N");
        var backup = path + "." + suffix + ".bak";
        var temporary = path + "." + suffix + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, metadata.GetRawText(), new UTF8Encoding(false), ct);
            ct.ThrowIfCancellationRequested();
            File.Replace(temporary, path, backup);
            return "已恢复无法解析的官方基础版本描述，原文件备份在 " + backup;
        }
        finally { File.Delete(temporary); }
    }

    private static async Task WriteMissingProfile(string path, JsonElement profile, CancellationToken ct)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temporary, profile.GetRawText(), new UTF8Encoding(false), ct);
            ct.ThrowIfCancellationRequested();
            try { File.Move(temporary, path); }
            catch (IOException) when (File.Exists(path)) { }
        }
        finally { File.Delete(temporary); }
    }

    private async Task<(JavaRuntime Runtime, bool ReplacedExplicit)> RepairJava(GameInstance instance, JsonElement metadata,
        IReadOnlyList<JsonElement> documents, int minimum, bool offline, DownloadOptions options, IProgress<DownloadProgress>? progress,
        Func<string, CancellationToken, Task<JavaRuntime>> probe, CancellationToken ct)
    {
        var requested = instance.EffectiveSettings.JavaPath;
        var mojangMajor = metadata.Get("javaVersion").Get("majorVersion").Number() ?? 8;
        var component = StrictSegment(metadata.Get("javaVersion").Get("component").Text() ?? "jre-legacy");
        JavaRuntime? java = null;
        bool replaceExplicit = false;
        if (requested is not null)
        {
            try
            {
                var candidate = await probe(requested, ct);
                if (candidate.MajorVersion >= minimum) java = candidate;
            }
            catch (InvalidDataException) { }
            replaceExplicit = java is null;
        }
        if (java is null)
        {
            var majors = LocalGameLauncher.AutomaticJavaMajors(instance, documents, minimum);
            try { java = await JavaRuntimeDiscovery.SelectAsync(instance, majors, probe, ct); }
            catch (InvalidDataException) when (!offline) { }
            if (java is null && (majors.Length != 0 && !majors.Contains(mojangMajor) || mojangMajor < minimum))
                throw new InvalidDataException("游戏和加载器指定的 Java 与 Mojang 提供的运行时不符，请在实例设置中选择兼容 Java。");
        }
        if (offline) return (java!, replaceExplicit);

        string runtimeRoot;
        if (java is null)
            runtimeRoot = SafePath(instance.RootDirectory, $"runtime/{component}");
        else
        {
            // A successful -version probe does not inspect the rest of a managed runtime.
            // Only repair a runtime we install at one of these exact layout locations.
            var parent = Path.Combine(instance.RootDirectory, "runtime");
            var managed = Path.Combine(parent, component);
            var isLegacyLayout = instance.Source == InstanceSource.Wonder && IsJavaInDirectory(java.Executable, parent);
            if (java.MajorVersion != mojangMajor || !isLegacyLayout && !IsJavaInDirectory(java.Executable, managed))
                return (java, replaceExplicit);
            runtimeRoot = isLegacyLayout ? SafePath(instance.RootDirectory, "runtime") : SafePath(instance.RootDirectory, "runtime/" + component);
        }
        var executable = await MojangJavaInstaller.InstallInDirectoryAsync(engine, metadata, runtimeRoot, options, progress, ct, java?.Architecture);
        var installed = await probe(executable, ct);
        if (installed.MajorVersion != mojangMajor) throw new InvalidDataException("安装后的 Java 主版本与官方清单不一致。");
        return (installed, replaceExplicit);
    }

    private static bool IsJavaInDirectory(string executable, string directory)
    {
        if (!Path.IsPathFullyQualified(executable)) return false;
        var name = OperatingSystem.IsWindows() ? "java.exe" : "java";
        foreach (var bin in new[] { "bin", "Contents/Home/bin", "jre.bundle/Contents/Home/bin" })
            if (WonderPath.Comparer.Equals(Path.GetFullPath(executable), Path.GetFullPath(Path.Combine(directory, bin, name)))) return true;
        return false;
    }

    private async Task InstallAssets(JsonElement metadata, string root, DownloadOptions options, IProgress<DownloadProgress>? progress,
        CancellationToken ct, bool skipIndex = false, bool skipLogging = false)
    {
        var assetIndex = metadata.Get("assetIndex");
        if (!skipIndex && assetIndex.ValueKind == JsonValueKind.Object)
        {
            var assetId = StrictSegment(assetIndex.Get("id").Text() ?? "");
            var indexPath = SafePath(root, $"assets/indexes/{assetId}.json");
            await engine.DownloadAsync(Descriptor(assetIndex, indexPath, MojangIndexHosts), options with { Source = DownloadSource.Official }, progress, ct);
            var objects = Json(indexPath).Get("objects");
            if (objects.ValueKind != JsonValueKind.Object) throw new InvalidDataException("资源索引缺少 objects。");
            var files = new Dictionary<string, DownloadFile>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in objects.EnumerateObject())
            {
                ct.ThrowIfCancellationRequested();
                var hash = item.Value.Get("hash").Text() ?? "";
                if (hash.Length != 40 || !hash.All(char.IsAsciiHexDigit)) throw new InvalidDataException("资源哈希无效。");
                if (files.ContainsKey(hash)) continue;
                var relative = hash[..2] + "/" + hash;
                files.Add(hash, new("https://resources.download.minecraft.net/" + relative, SafePath(root, "assets/objects/" + relative),
                    hash, "SHA1", Long(item.Value.Get("size"))));
            }
            await engine.DownloadManyAsync(files.Values.ToArray(), options, progress, ct);
        }
        var log = metadata.Get("logging").Get("client").Get("file");
        if (!skipLogging && log.ValueKind == JsonValueKind.Object)
            await engine.DownloadAsync(Descriptor(log, SafePath(root, "assets/log_configs/" + StrictSegment(log.Get("id").Text() ?? "")), MojangPayloadHosts), options, progress, ct);
    }

    private async Task<InstanceRepairResult> CheckOffline(GameInstance instance, DownloadOptions options, IProgress<DownloadProgress>? progress,
        Func<string, CancellationToken, Task<JavaRuntime>> probe, CancellationToken ct)
    {
        // Without an official manifest, local descriptors are used only to inspect local files.
        // Never issue network requests or write to paths supplied by an imported profile.
        progress?.Report(new("官方清单不可用，按本机版本描述离线核查"));
        IReadOnlyList<JsonElement> documents;
        try { documents = LocalGameLauncher.ReadVersionDocuments(instance, ct); }
        catch (Exception ex) when (ex is IOException or JsonException or InvalidDataException)
        {
            throw new IOException("无法连接官方清单，本机版本描述也无法读取。请联网后重试：" + ex.Message, ex);
        }
        var minimum = documents.Max(d => d.Get("javaVersion").Get("majorVersion").Number() ?? 0);
        var java = await RepairJava(instance, documents[0], documents, minimum, true, options, progress, probe, ct);
        try { await LocalGameLauncher.VerifyFilesAsync(instance, documents, java.Runtime, null, ct); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException)
        {
            throw new IOException("离线检查发现文件缺失或损坏，请联网后修复：" + ex.Message, ex);
        }
        return new(java.ReplacedExplicit ? java.Runtime.Executable : null,
            [$"官方清单不可用。已按本机描述离线核查客户端、依赖和资源，并找到 Java {java.Runtime.MajorVersion}。未提供校验值的文件仅确认存在。"]);
    }
}
