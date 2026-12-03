// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Security.Cryptography;
using System.Text.Json;
using Wonder.Core;
using static Wonder.Infrastructure.LocalFiles;

namespace Wonder.Infrastructure;

public sealed partial class MinecraftDownloadCatalog
{
    private static readonly string[] RepairMavenRepositories =
    [
        "https://libraries.minecraft.net/", "https://maven.minecraftforge.net/", "https://files.minecraftforge.net/maven/",
        "https://maven.neoforged.net/releases/", "https://maven.fabricmc.net/", "https://maven.quiltmc.org/repository/release/",
        "https://repo.maven.apache.org/maven2/", "https://repo1.maven.org/maven2/"
    ];

    private enum SourceLibraryOutcome { Healthy, Repaired, NeedsAttention }

    private async Task<SourceLibraryOutcome> CheckOrRepairSourceLibrary(GameInstance instance, GameLibraryFile file, string actualPath,
        DownloadOptions options, IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        try
        {
            var library = file.Library;
            var artifact = file.Descriptor;
            var legacy = file.NativeClassifier is null ? library : default;
            var checksums = legacy.Get("checksums").Items().ToArray();
            byte[]? originalHash = null;
            if (File.Exists(actualPath))
            {
                // Keep the checked bytes stable until we have recorded the original for publication.
                await using var original = File.OpenRead(actualPath);
                try
                {
                    await LocalGameLauncher.VerifyDescriptor(actualPath, artifact, ct, legacy);
                    return SourceLibraryOutcome.Healthy;
                }
                catch (InvalidDataException)
                {
                    if (HashedFile(artifact, "", actualPath) is null && HashedFile(legacy, "", actualPath) is null && checksums.Length == 0)
                        return SourceLibraryOutcome.NeedsAttention;
                    originalHash = await SHA256.HashDataAsync(original, ct);
                }
            }
            if (library.EnumerateObject().Any(property => property.Name is "MMC-hint" or "MMC-filename" or "MMC-absoluteUrl") ||
                file.Name.IndexOf('@') != file.Name.LastIndexOf('@')) return SourceLibraryOutcome.NeedsAttention;
            var relative = LaunchArguments.Maven(file.Name, file.NativeClassifier);
            if (!string.Equals(relative, file.RelativePath, StringComparison.Ordinal)) return SourceLibraryOutcome.NeedsAttention;
            var destination = SafePath(instance.LibraryDirectory, relative);
            if (!WonderPath.Comparer.Equals(destination, actualPath)) return SourceLibraryOutcome.NeedsAttention;

            var url = SourceMavenUrl(library, artifact, relative);
            if (url is null) return SourceLibraryOutcome.NeedsAttention;
            var hash = await OfficialMavenSha1(url, options, ct);
            // Local metadata can describe a modified JAR under a public coordinate.
            if (artifact.Get("sha1").Text() is { } wanted && !string.Equals(wanted, hash, StringComparison.OrdinalIgnoreCase) ||
                legacy.Get("sha1").Text() is { } legacySha1 && !string.Equals(legacySha1, hash, StringComparison.OrdinalIgnoreCase) ||
                checksums.Length > 0 && !checksums.Any(sum => string.Equals(sum.Text(), hash, StringComparison.OrdinalIgnoreCase)))
                return SourceLibraryOutcome.NeedsAttention;

            var directory = Path.GetDirectoryName(destination)!;
            var staging = Directory.CreateDirectory(Path.Combine(directory, ".wonder-repair-" + Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                var staged = Path.Combine(staging, Path.GetFileName(destination));
                var size = Long(artifact.Get("size")) ?? Long(legacy.Get("size"));
                await engine.DownloadAsync(new(url, staged, hash, "SHA1", size), options, progress, ct);
                await LocalGameLauncher.VerifyDescriptor(staged, artifact, ct, legacy);
                ct.ThrowIfCancellationRequested();
                destination = SafePath(instance.LibraryDirectory, relative);
                if (originalHash is null) File.Move(staged, destination);
                else if (!await ReplaceUnchangedLibrary(destination, originalHash, staged, ct)) return SourceLibraryOutcome.NeedsAttention;
                return SourceLibraryOutcome.Repaired;
            }
            finally { Directory.Delete(staging, recursive: true); }
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error is
            IOException or InvalidDataException or HttpRequestException or TimeoutException or UnauthorizedAccessException)
        {
            return SourceLibraryOutcome.NeedsAttention;
        }
    }

    private static async Task<bool> ReplaceUnchangedLibrary(string destination, byte[] originalHash, string staged, CancellationToken ct)
    {
        // Move the actual directory entry aside before comparing. A concurrent publisher can create
        // a new destination at any time; neither publishing nor restoring may overwrite that entry.
        var previous = destination + ".wonder-repair-" + Guid.NewGuid().ToString("N") + ".bak";
        File.Move(destination, previous);
        var published = false;
        try
        {
            await using var input = File.OpenRead(previous);
            if (!(await SHA256.HashDataAsync(input, ct)).AsSpan().SequenceEqual(originalHash)) return false;
            ct.ThrowIfCancellationRequested();
            File.Move(staged, destination);
            published = true;
            return true;
        }
        finally
        {
            if (published) File.Delete(previous);
            else if (!Path.Exists(destination)) File.Move(previous, destination);
        }
    }

    private static string? SourceMavenUrl(JsonElement library, JsonElement artifact, string relative)
    {
        var escaped = string.Join('/', relative.Split('/').Select(segment => Escape(segment).Replace("%2B", "+", StringComparison.Ordinal)));
        var declaredRoot = library.Get("url").Text();
        var roots = declaredRoot is null ? RepairMavenRepositories :
            RepairMavenRepositories.Where(root => root == declaredRoot.TrimEnd('/') + "/").ToArray();
        if (artifact.ValueKind == JsonValueKind.Object)
        {
            // Forge processor outputs have an artifact path and hashes but no downloadable URL.
            var declared = artifact.Get("url").Text()?.Replace("%2B", "+", StringComparison.OrdinalIgnoreCase);
            return roots.Select(root => root + escaped).FirstOrDefault(url => url == declared);
        }
        return roots.FirstOrDefault() is { } repository ? repository + escaped : null;
    }
}
