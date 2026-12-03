// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.Text.Json;
using Wonder.Core;
using static Wonder.Infrastructure.LocalFiles;

namespace Wonder.Infrastructure;

public sealed partial class InstanceFileOperations
{
    private const string PrismCopy = "instances/WonderCopy";
    private static readonly HashSet<string> PlayerDataNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "mods", "config", "defaultconfigs", "kubejs", "scripts", "resources", "resourcepacks", "shaderpacks", "saves",
        "screenshots", "schematics", "blueprints", "journeymap", "XaeroWaypoints", "XaeroWorldMap", "servers.dat",
        "options.txt", "optionsof.txt", "optionsshaders.txt", "hotbar.nbt", "knownkeys.txt"
    };

    private static bool ExcludedPrivateName(string name) => name.Equals(WonderInstanceConfigurationStore.FileName, StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("launcher_", StringComparison.OrdinalIgnoreCase) || name.StartsWith("launcher-", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("accounts.json", StringComparison.OrdinalIgnoreCase) || name.Equals("usercache.json", StringComparison.OrdinalIgnoreCase) ||
        name.Equals("logs", StringComparison.OrdinalIgnoreCase) || name.Equals("crash-reports", StringComparison.OrdinalIgnoreCase);

    private static Dictionary<string, string> BackupSources(GameInstance instance, bool privateRoot, bool saves, CancellationToken ct)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        void Add(string path, string relative)
        {
            ct.ThrowIfCancellationRequested();
            EnsurePathWithoutLinks(path);
            if (!File.Exists(path)) return;
            CheckBackupPath(relative);
            if (!result.TryAdd(relative, path) && !WonderPath.Comparer.Equals(result[relative], path))
                throw new IOException("备份中文件路径冲突：" + relative);
        }
        void Tree(string path, string relative)
        {
            ct.ThrowIfCancellationRequested();
            EnsurePathWithoutLinks(path);
            if (!Directory.Exists(path)) { Add(path, relative); return; }
            foreach (var child in Directory.EnumerateFileSystemEntries(path))
                Tree(child, relative + "/" + Path.GetFileName(child));
        }
        var game = instance.EffectiveSettings.GameDirectory!;
        var prism = instance.Source is InstanceSource.Prism or InstanceSource.MultiMc;
        EnsurePathWithoutLinks(instance.RootDirectory);
        EnsurePathWithoutLinks(game);
        if (privateRoot)
        {
            foreach (var path in Directory.EnumerateFileSystemEntries(instance.RootDirectory))
            {
                var name = Path.GetFileName(path);
                if (!ExcludedPrivateName(name) && (saves || !name.Equals("saves", StringComparison.OrdinalIgnoreCase))) Tree(path, name);
            }
            return result;
        }

        var privateGameData = prism ? WonderPath.Comparer.Equals(Path.GetFullPath(game), Path.GetFullPath(instance.DefaultGameDirectory)) && IsBackupChild(game, instance.SourcePath)
            : WonderPath.Comparer.Equals(Path.GetFullPath(game), Path.Combine(instance.VersionsDirectory, instance.VersionId));
        if (Directory.Exists(game))
            foreach (var path in Directory.EnumerateFileSystemEntries(game))
            {
                var name = Path.GetFileName(path);
                var isVersionFile = !prism && (name.Equals(instance.VersionId + ".json", StringComparison.OrdinalIgnoreCase) ||
                    name.Equals(instance.VersionId + ".jar", StringComparison.OrdinalIgnoreCase));
                if ((PlayerDataNames.Contains(name) || privateGameData && !ExcludedPrivateName(name) && !isVersionFile) &&
                    (saves || !name.Equals("saves", StringComparison.OrdinalIgnoreCase)))
                    Tree(path, prism ? PrismCopy + "/.minecraft/" + name : name);
            }
        EnsurePathWithoutLinks(instance.SourcePath);
        var documents = LocalGameLauncher.ReadVersionDocuments(instance, ct);
        if (prism)
        {
            var pack = Path.Combine(instance.SourcePath, "mmc-pack.json");
            Add(pack, PrismCopy + "/mmc-pack.json");
            foreach (var component in Json(pack).Get("components").Items())
            {
                if (component.Get("disabled").Boolean() == true) continue;
                var uid = Segment(component.Get("uid").Text() ?? "");
                var version = Segment(component.Get("version").Text() ?? "");
                var patch = Path.Combine(instance.SourcePath, "patches", uid + ".json");
                if (File.Exists(patch)) Add(patch, PrismCopy + "/patches/" + uid + ".json");
                else Add(Under(instance.RootDirectory, $"meta/{uid}/{version}.json"), $"meta/{uid}/{version}.json");
            }
        }
        else
        {
            var current = instance.MetadataPaths.Single();
            foreach (var document in documents.AsEnumerable().Reverse())
            {
                var relative = Path.GetRelativePath(instance.VersionsDirectory, current).Replace(Path.DirectorySeparatorChar, '/');
                Add(current, "versions/" + relative);
                if (document.Get("inheritsFrom").Text() is { } parent) current = Under(instance.VersionsDirectory, $"{Segment(parent)}/{parent}.json");
            }
        }
        void AddLibrary(string path)
        {
            if (prism && instance.LocalLibraryDirectory is { } local && IsBackupChild(path, local))
                Add(path, PrismCopy + "/libraries/" + Path.GetRelativePath(local, path).Replace(Path.DirectorySeparatorChar, '/'));
            else
                Add(path, "libraries/" + Path.GetRelativePath(instance.LibraryDirectory, path).Replace(Path.DirectorySeparatorChar, '/'));
        }
        foreach (var document in documents)
        foreach (var library in document.Get("libraries").Items().Concat(document.Get("+libraries").Items()))
        {
            var downloads = library.Get("downloads");
            if (downloads.ValueKind == JsonValueKind.Undefined || downloads.Get("artifact").ValueKind == JsonValueKind.Object)
                AddLibrary(LocalGameLauncher.LibraryPath(instance, library, library.Get("name").Text() ?? ""));
            var natives = library.Get("natives");
            if (natives.ValueKind == JsonValueKind.Object)
                foreach (var item in natives.EnumerateObject())
                    foreach (var bits in new[] { "32", "64" })
                        if (item.Value.Text() is { } template)
                            AddLibrary(Under(instance.LibraryDirectory, new GameLibraryFile(library, template.Replace("${arch}", bits)).RelativePath));
        }
        if (LocalGameLauncher.SelectedClient(instance, documents).Path is { } client)
        {
            if (prism) AddLibrary(client);
            else Add(client, "versions/" + Path.GetRelativePath(instance.VersionsDirectory, client).Replace(Path.DirectorySeparatorChar, '/'));
        }
        if (documents.Aggregate((LocalGameLauncher.AssetIndexReference?)null, LocalGameLauncher.SelectAssetIndex) is { } assets)
        {
            var (path, id) = LocalGameLauncher.ResolveAssetIndex(Path.Combine(instance.AssetsDirectory, "indexes"), assets);
            Add(path, "assets/indexes/" + id + ".json");
            var objects = Json(path).Get("objects");
            if (objects.ValueKind != JsonValueKind.Object) throw new InvalidDataException("资源索引缺少 objects：" + path);
            foreach (var entry in objects.EnumerateObject())
            {
                var hash = entry.Value.Get("hash").Text();
                if (hash is not { Length: 40 } || !hash.All(char.IsAsciiHexDigit)) throw new InvalidDataException("资源索引中的散列无效：" + path);
                var relative = $"objects/{hash[..2]}/{hash}";
                Add(Under(instance.AssetsDirectory, relative), "assets/" + relative);
            }
        }
        var logging = documents.Select(d => d.Get("logging").Get("client")).LastOrDefault(log => log.ValueKind == JsonValueKind.Object);
        if (logging.Get("file").Get("id").Text() is { } logId)
            Add(Under(instance.AssetsDirectory, "log_configs/" + Segment(logId)), "assets/log_configs/" + logId);
        // An installed Wonder runtime may remain part of the engine even when game data is shared.
        if (instance.Source == InstanceSource.Wonder) Tree(Path.Combine(instance.RootDirectory, "runtime"), "runtime");
        return result;
    }

    private static bool IsBackupChild(string path, string root) => Path.GetFullPath(path).StartsWith(
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(root)) + Path.DirectorySeparatorChar, WonderPath.Comparison);
}
