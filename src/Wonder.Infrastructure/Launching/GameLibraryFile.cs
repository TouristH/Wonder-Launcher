// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Text.Json;
using static Wonder.Infrastructure.LocalFiles;

namespace Wonder.Infrastructure;

internal readonly record struct GameLibraryFile(JsonElement Library, string? NativeClassifier)
{
    internal static readonly IReadOnlyDictionary<string, bool> Features = new Dictionary<string, bool>
        { ["has_custom_resolution"] = true, ["is_demo_user"] = false };

    public string Name => Library.Get("name").Text() ?? throw new InvalidDataException("依赖库缺少坐标。");
    public JsonElement Descriptor => NativeClassifier is { } classifier
        ? Library.Get("downloads").Get("classifiers").Get(classifier) : Library.Get("downloads").Get("artifact");
    public string RelativePath => Descriptor.Get("path").Text() ?? LaunchArguments.Maven(Name, NativeClassifier);

    public static IEnumerable<GameLibraryFile> ForDocument(JsonElement document, string architecture)
    {
        var os = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "osx" : "linux";
        foreach (var library in document.Get("libraries").Items().Concat(document.Get("+libraries").Items()))
        {
            if (!LaunchArguments.Allowed(library, architecture, Features)) continue;
            var downloads = library.Get("downloads");
            if (downloads.Get("artifact").ValueKind == JsonValueKind.Object || downloads.ValueKind == JsonValueKind.Undefined)
                yield return new(library, null);
            if (library.Get("natives").Get(os).Text() is { } native)
                yield return new(library, native.Replace("${arch}", architecture.Contains("64", StringComparison.Ordinal) ? "64" : "32"));
        }
    }

    public static IEnumerable<GameLibraryFile> Resolve(IEnumerable<JsonElement> documents, string architecture)
    {
        // Match rules before applying inheritance. Classpath and native artifacts can be
        // supplied by separate entries with the same Maven name. Replace each role independently.
        var selected = new Dictionary<(string, bool), IEnumerable<GameLibraryFile>>();
        foreach (var document in documents)
        {
            var groups = ForDocument(document, architecture).GroupBy(file => (LaunchArguments.LibraryKey(file.Library), file.NativeClassifier is not null));
            foreach (var group in groups) selected[group.Key] = group;
        }
        return selected.Values.SelectMany(group => group);
    }
}
