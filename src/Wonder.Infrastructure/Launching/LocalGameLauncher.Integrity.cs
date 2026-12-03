// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using Wonder.Core;
using static Wonder.Infrastructure.LocalFiles;

namespace Wonder.Infrastructure;

public sealed partial class LocalGameLauncher
{
    public async Task VerifyAsync(LaunchRequest request, IProgress<string>? progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        request.Instance.Validate();
        var instance = request.Instance;
        progress?.Report("正在读取版本描述并检查 Java…");
        var documents = await Task.Run(() => ReadVersionDocuments(instance, ct), ct).ConfigureAwait(false);
        var java = await SelectJavaAsync(instance, documents, ct).ConfigureAwait(false);
        await VerifyFilesAsync(instance, documents, java, progress, ct).ConfigureAwait(false);
    }

    internal static async Task VerifyFilesAsync(GameInstance instance, IReadOnlyList<JsonElement> documents,
        JavaRuntime java, IProgress<string>? progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        progress?.Report($"正在校验客户端和 Java {java.MajorVersion}（{java.Architecture}）所需的依赖…");
        var client = SelectedClient(instance, documents);
        if (client.Path is null) throw new InvalidDataException("实例缺少客户端 JAR 描述。");
        await VerifyDescriptor(client.Path, client.Descriptor, ct).ConfigureAwait(false);

        foreach (var file in GameLibraryFile.Resolve(documents, java.Architecture))
        {
            ct.ThrowIfCancellationRequested();
            var path = file.NativeClassifier is null ? LibraryPath(instance, file.Library, file.Name) : Under(instance.LibraryDirectory, file.RelativePath);
            var legacy = file.NativeClassifier is null ? file.Library : default;
            await VerifyDescriptor(path, file.Descriptor, ct, legacy).ConfigureAwait(false);
        }

        var logging = documents.Select(d => d.Get("logging").Get("client")).LastOrDefault(log => log.ValueKind == JsonValueKind.Object);
        var logFile = logging.Get("file");
        if (logging.Get("argument").Text() is not null && logFile.Get("id").Text() is { } logId)
        {
            var logPath = Under(Path.Combine(instance.AssetsDirectory, "log_configs"), Segment(logId));
            // The launch plan supplies its own console logger when this optional file is absent.
            if (File.Exists(logPath)) await VerifyDescriptor(logPath, logFile, ct).ConfigureAwait(false);
        }
        if (documents.Aggregate((AssetIndexReference?)null, SelectAssetIndex) is { } assets)
            await VerifyAssetsAsync(instance.AssetsDirectory, assets, progress, ct).ConfigureAwait(false);
        ct.ThrowIfCancellationRequested();
    }

    internal static (string? Path, JsonElement Descriptor) SelectedClient(GameInstance instance, IReadOnlyList<JsonElement> documents)
    {
        string? path = null;
        JsonElement descriptor = default;
        var prism = instance.Source is InstanceSource.Prism or InstanceSource.MultiMc;
        foreach (var document in documents)
        {
            string? nextPath;
            JsonElement nextDescriptor;
            var mainJar = document.Get("mainJar");
            if (prism && mainJar.Get("name").Text() is { } name)
            {
                nextPath = LibraryPath(instance, mainJar, name);
                nextDescriptor = mainJar.Get("downloads").Get("artifact");
                if (nextDescriptor.ValueKind != JsonValueKind.Object || StrongestHash(nextDescriptor).Digest is null && StrongestHash(mainJar).Digest is not null)
                    nextDescriptor = mainJar;
            }
            else if (!prism && (document.Get("jar").Text() ?? (document.Get("inheritsFrom").Text() is null ? document.Get("id").Text() : null)) is { } jar)
            {
                nextPath = Under(instance.VersionsDirectory, $"{Segment(jar)}/{jar}.jar");
                nextDescriptor = document.Get("downloads").Get("client");
            }
            else continue;
            // A child can explicitly select its parent's JAR without repeating the parent's checksums.
            if (!WonderPath.Comparer.Equals(path, nextPath) || StrongestHash(nextDescriptor).Digest is not null ||
                ExpectedSize(nextDescriptor) is { } newSize && newSize != ExpectedSize(descriptor))
                descriptor = nextDescriptor;
            path = nextPath;
        }
        return (path, descriptor);
    }

    internal static async Task VerifyAssetsAsync(string directory, AssetIndexReference reference, IProgress<string>? progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        progress?.Report("正在校验资源索引…");
        var (indexPath, indexId) = ResolveAssetIndex(Path.Combine(directory, "indexes"), reference);
        await VerifyFile(indexPath, reference.Size, reference.Algorithm, reference.Hash, default, ct).ConfigureAwait(false);
        var objects = Json(indexPath).Get("objects");
        if (objects.ValueKind != JsonValueKind.Object) throw new InvalidDataException("资源索引缺少 objects：" + indexPath);
        var checkedHashes = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
        var total = objects.GetPropertyCount();
        var completed = 0;
        var refresh = Stopwatch.StartNew();
        progress?.Report($"正在校验资源 {indexId}（0/{total}）…");
        foreach (var entry in objects.EnumerateObject())
        {
            ct.ThrowIfCancellationRequested();
            var hash = entry.Value.Get("hash").Text() ?? "";
            if (hash.Length != 40 || !hash.All(char.IsAsciiHexDigit)) throw new InvalidDataException("资源索引包含无效 SHA-1：" + entry.Name);
            var size = ExpectedSize(entry.Value);
            if (checkedHashes.TryGetValue(hash, out var length))
            {
                if (size.HasValue && size != length) throw new InvalidDataException("资源大小与索引不符：" + entry.Name);
            }
            else
            {
                var path = Under(directory, "objects/" + hash[..2] + "/" + hash);
                checkedHashes[hash] = await VerifyFile(path, size, HashAlgorithmName.SHA1, hash, default, ct).ConfigureAwait(false);
            }
            completed++;
            if (progress is not null && refresh.ElapsedMilliseconds >= 250)
            {
                progress.Report($"正在校验资源 {indexId}（{completed}/{total}）…");
                refresh.Restart();
            }
        }
        progress?.Report($"已校验 {checkedHashes.Count} 个资源文件。");
    }

    internal static Task VerifyDescriptor(string path, JsonElement descriptor, CancellationToken ct, JsonElement library = default)
    {
        var (algorithm, digest) = StrongestHash(descriptor);
        if (digest is null) (algorithm, digest) = StrongestHash(library);
        return VerifyFile(path, ExpectedSize(descriptor) ?? ExpectedSize(library), algorithm, digest, library.Get("checksums"), ct);
    }

    internal static (HashAlgorithmName Algorithm, string? Digest) StrongestHash(JsonElement descriptor)
    {
        if (NonEmpty(descriptor.Get("sha512").Text()) is { } sha512) return (HashAlgorithmName.SHA512, sha512);
        if (NonEmpty(descriptor.Get("sha256").Text()) is { } sha256) return (HashAlgorithmName.SHA256, sha256);
        return (HashAlgorithmName.SHA1, NonEmpty(descriptor.Get("sha1").Text()));
    }

    private static long? ExpectedSize(JsonElement descriptor) => descriptor.Get("size") is { ValueKind: JsonValueKind.Number } size &&
        size.TryGetInt64(out var value) ? value : null;

    private static async Task<long> VerifyFile(string path, long? size, HashAlgorithmName algorithm, string? digest, JsonElement legacyChecksums, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            // Open even without a digest, so an unreadable custom JAR is reported before Java starts.
            await using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 65536,
                FileOptions.Asynchronous | FileOptions.SequentialScan);
            if (stream.Length == 0 && path.EndsWith(".jar", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("启动所需的 JAR 文件为空：" + path);
            if (size.HasValue && size != stream.Length) throw new InvalidDataException("文件大小与版本描述不符：" + path);
            var alternatives = digest is null && legacyChecksums.ValueKind == JsonValueKind.Array
                ? legacyChecksums.EnumerateArray().Select(item => item.Text()).OfType<string>().ToArray() : [];
            if (digest is null && alternatives.Length == 0) return stream.Length;
            var result = await CryptographicOperations.HashDataAsync(algorithm, stream, ct).ConfigureAwait(false);
            var actual = Convert.ToHexString(result);
            if (digest is not null ? !actual.Equals(digest, StringComparison.OrdinalIgnoreCase) : !alternatives.Contains(actual, StringComparer.OrdinalIgnoreCase))
                throw new InvalidDataException($"文件 {algorithm.Name} 校验不符：{path}");
            return stream.Length;
        }
        catch (FileNotFoundException) { throw new FileNotFoundException("缺少启动所需文件：" + path, path); }
        catch (DirectoryNotFoundException ex) { throw new FileNotFoundException("缺少启动所需文件：" + path, path, ex); }
    }
}
