// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.Text;
using System.Text.Json;
using Wonder.Core;
using static Wonder.Core.ModpackExportCategory;

namespace Wonder.Infrastructure;

public sealed partial class MinecraftDownloadCatalog
{
    private static readonly string[] ExportFolders =
    [
        "mods", "config", "defaultconfigs", "resourcepacks", "shaderpacks", "screenshots", "saves",
        "XaeroWaypoints", "XaeroWorldMap", "xaero/minimap", "xaero/world-map", "journeymap/data", "voxelmap",
        ".wonder-disabled/resourcepacks", ".wonder-disabled/shaderpacks"
    ];
    private static readonly string[] ExportGameFiles =
        ["options.txt", "optionsof.txt", "optionsshaders.txt", "command_history.txt", "hotbar.nbt", "servers.dat"];
    private static readonly HashSet<string> ScreenshotFormats = new(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".webp", ".bmp", ".gif" };
    private static readonly HashSet<string> PrivateExportNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "accounts", "launcher_accounts", "launcher_msa_credentials", "launcher_profiles", "usercache", "credentials",
        "access_token", "refresh_token", "passwords", "secrets", "private_key", "authlib-injector"
    };
    private static readonly EnumerationOptions ExportEnumeration = new()
    {
        AttributesToSkip = FileAttributes.ReparsePoint | FileAttributes.Hidden | FileAttributes.System, IgnoreInaccessible = false
    };

    public static IReadOnlyList<ModpackExportItem> ListModpackExportFiles(GameInstance instance, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var root = instance.EffectiveSettings.GameDirectory!;
        if (!Path.IsPathFullyQualified(root)) throw new ArgumentException("实例的实际游戏目录必须是完整路径。");
        var result = new List<ModpackExportItem>();
        var activeResources = ReadSelectedResourcePacks(ReadOptionalSettings(root, "options.txt"));
        var iris = ReadOptionalSettings(root, "config/iris.properties");
        var optifine = ReadOptionalSettings(root, "optionsshaders.txt");
        var activeShader = ShaderPackName(iris ?? optifine);
        if (iris is not null && optifine is not null && !WonderPath.Comparer.Equals(activeShader, ShaderPackName(optifine)))
            activeShader = null;

        void Add(FileInfo file, string relative, bool wholeWorld = false)
        {
            ct.ThrowIfCancellationRequested();
            try
            {
                if (!file.Exists)
                {
                    if (wholeWorld) throw new FileNotFoundException("存档文件已移动。", file.FullName);
                    return;
                }
                if ((file.Attributes & ExportEnumeration.AttributesToSkip) != 0) return;
                if (ClassifyModpackExportFile(relative, file.Length) is not { } item) return;
                if (item.Category is ModConfiguration or GameSettings || IsShaderSetting(relative) || IsWorldConfig(relative))
                {
                    var configuration = ReadExportText(file.FullName);
                    if (configuration is null)
                    {
                        if (wholeWorld) throw new IOException("无法读取存档配置：" + relative);
                        return;
                    }
                    if (PrivateConfig.IsMatch(configuration)) return;
                }
                result.Add(item);
            }
            catch (Exception error) when (!wholeWorld && error is (IOException or UnauthorizedAccessException)) { }
        }

        void Visit(DirectoryInfo directory, string prefix, bool collectionRoot = false, bool wholeWorld = false)
        {
            ct.ThrowIfCancellationRequested();
            if (!directory.Exists)
            {
                if (wholeWorld) throw new DirectoryNotFoundException(directory.FullName);
                return;
            }
            if ((directory.Attributes & FileAttributes.ReparsePoint) != 0) return;
            foreach (var child in directory.EnumerateFileSystemInfos("*", ExportEnumeration))
            {
                ct.ThrowIfCancellationRequested();
                if (child.Name.StartsWith('.') || IsPrivateExportName(child.Name)) continue;
                var relative = prefix + "/" + child.Name;
                if (child is FileInfo file) Add(file, relative, wholeWorld);
                else if (child is DirectoryInfo folder)
                {
                    var start = result.Count;
                    try
                    {
                        if (!collectionRoot || IsExportGroup(prefix, folder))
                            Visit(folder, relative, wholeWorld: wholeWorld || prefix == "saves");
                    }
                    catch (Exception error) when (!wholeWorld && error is (IOException or UnauthorizedAccessException))
                    {
                        // A world whose data could not all be enumerated cannot be offered as a complete group.
                        if (prefix == "saves") result.RemoveRange(start, result.Count - start);
                    }
                }
            }
        }

        foreach (var name in ExportGameFiles)
        {
            try { Add(new FileInfo(SafePath(root, name)), name); }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException) { }
        }
        foreach (var prefix in ExportFolders)
        {
            try { Visit(new DirectoryInfo(SafePath(root, prefix)), prefix, collectionRoot: true); }
            catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException) { }
        }
        if (activeShader is not null && !result.Any(item => item.Category == ShaderPacks &&
            !IsShaderSetting(item.RelativePath) && IsActivePack(item, activeResources, activeShader))) activeShader = null;
        for (var i = 0; i < result.Count; i++)
        {
            ct.ThrowIfCancellationRequested();
            var item = result[i];
            if (item.Category is ResourcePacks or ShaderPacks && IsActivePack(item, activeResources, activeShader))
                result[i] = item with { SelectedByDefault = true };
        }
        ct.ThrowIfCancellationRequested();
        var ordered = result.OrderBy(item => item.Category).ThenBy(item => item.Group, StringComparer.OrdinalIgnoreCase)
            .ThenBy(item => item.RelativePath, StringComparer.OrdinalIgnoreCase).ToArray();
        ct.ThrowIfCancellationRequested();
        return ordered;
    }

    private static bool IsExportGroup(string prefix, DirectoryInfo folder) => prefix switch
    {
        "mods" => false,
        "saves" => Ordinary(new FileInfo(Path.Combine(folder.FullName, "level.dat"))) || Ordinary(new FileInfo(Path.Combine(folder.FullName, "level.dat_old"))),
        "resourcepacks" or ".wonder-disabled/resourcepacks" => Ordinary(new FileInfo(Path.Combine(folder.FullName, "pack.mcmeta"))),
        "shaderpacks" or ".wonder-disabled/shaderpacks" => Ordinary(new DirectoryInfo(Path.Combine(folder.FullName, "shaders"))),
        _ => true
    };

    private static bool Ordinary(FileSystemInfo entry) => entry.Exists && (entry.Attributes & ExportEnumeration.AttributesToSkip) == 0;

    private static string? ReadOptionalSettings(string root, string relative)
    {
        try
        {
            var path = SafePath(root, relative);
            return File.Exists(path) ? ReadExportText(path) : null;
        }
        catch (Exception error) when (error is InvalidDataException or IOException or UnauthorizedAccessException) { return null; }
    }

    private static string? ReadExportText(string path)
    {
        try
        {
            using var input = File.OpenRead(path);
            if (input.Length > MaxConfigBytes) return null;
            var bytes = new byte[(int)input.Length];
            input.ReadExactly(bytes);
            if (input.ReadByte() >= 0) return null;
            var text = new UTF8Encoding(false, true).GetString(bytes).TrimStart('\uFEFF');
            return text.Contains('\0') ? null : text;
        }
        catch (DecoderFallbackException) { return null; }
    }

    private static HashSet<string> ReadSelectedResourcePacks(string? options)
    {
        var packs = new HashSet<string>(WonderPath.Comparer);
        using var reader = new StringReader(options ?? "");
        while (reader.ReadLine() is { } line)
        {
            if (!line.StartsWith("resourcePacks:", StringComparison.Ordinal)) continue;
            try
            {
                using var json = JsonDocument.Parse(line["resourcePacks:".Length..]);
                if (json.RootElement.ValueKind != JsonValueKind.Array) break;
                foreach (var id in json.RootElement.EnumerateArray())
                {
                    if (id.ValueKind != JsonValueKind.String || id.GetString() is not { } name) continue;
                    if (name.StartsWith("file/", StringComparison.Ordinal)) packs.Add(name[5..]);
                    else if (name is not ("vanilla" or "programmer_art" or "high_contrast")) packs.Add(name);
                }
            }
            catch (JsonException) { /* Older or malformed options cannot identify active packs. */ }
            break;
        }
        return packs;
    }

    private static string? ShaderPackName(string? settings)
    {
        using var reader = new StringReader(settings ?? "");
        string? pack = null;
        while (reader.ReadLine() is { } line)
        {
            var split = line.IndexOf('=');
            if (split < 0) continue;
            var key = line[..split].Trim();
            var value = line[(split + 1)..].Trim();
            if (key == "enableShaders" && value.Equals("false", StringComparison.OrdinalIgnoreCase)) return null;
            if (key == "shaderPack") pack = value;
        }
        return string.IsNullOrEmpty(pack) || pack is "OFF" or "(internal)" ? null : pack;
    }

    private static bool IsActivePack(ModpackExportItem item, HashSet<string> activeResources, string? activeShader)
    {
        var parts = item.RelativePath.Split('/');
        if (parts[0] == ".wonder-disabled") return false;
        if (parts.Length == 1 || parts[0] == "config") return activeShader is not null;
        var name = parts[1];
        if (parts[0] == "shaderpacks" && parts.Length == 2 && name.EndsWith(".txt", StringComparison.OrdinalIgnoreCase))
            name = name[..^4];
        if (name.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase)) return false;
        return item.Category == ResourcePacks ? activeResources.Contains(name) : WonderPath.Comparer.Equals(name, activeShader);
    }

    private static bool IsPrivateExportName(string name) =>
        PrivateExportNames.Contains(Path.GetFileNameWithoutExtension(name)) || Path.GetExtension(name).ToLowerInvariant() is ".pem" or ".key" or ".pfx" or ".p12" or ".kdbx";

    private static bool IsConfigExtension(string extension) => ConfigExtensions.Contains(extension) ||
        extension.ToLowerInvariant() is ".txt" or ".xml" or ".snbt" or ".hjson";

    private static bool IsWorldConfig(string relative)
    {
        if (!relative.StartsWith("saves/", StringComparison.OrdinalIgnoreCase)) return false;
        var parts = relative.Split('/');
        return parts.Length >= 4 && parts[2].ToLowerInvariant() is "serverconfig" or "config" && IsConfigExtension(Path.GetExtension(parts[^1]));
    }

    private static bool IsModpackMapData(string relative)
    {
        foreach (var prefix in MapFolders)
            if (relative.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static readonly string[] MapFolders =
        ["XaeroWaypoints/", "XaeroWorldMap/", "voxelmap/", "xaero/minimap/", "xaero/world-map/", "journeymap/data/", "config/VoxelMods/voxelMap/"];

    internal static ModpackExportItem? ClassifyModpackExportFile(string relative, long size)
    {
        if (size < 0 || string.IsNullOrEmpty(relative) || relative.Contains('\\') || relative.Contains(':') || Path.IsPathRooted(relative)) return null;
        var parts = relative.Split('/');
        var stashed = parts[0] == ".wonder-disabled";
        var offset = stashed ? 1 : 0;
        if (parts.Length <= offset || parts.Skip(offset).Any(part =>
            part.Length == 0 || part[0] == '.' || part.Any(char.IsControl) || IsPrivateExportName(part))) return null;
        var folder = parts[offset].ToLowerInvariant();
        if (stashed && folder is not ("resourcepacks" or "shaderpacks")) return null;
        var name = parts[^1];
        var extension = Path.GetExtension(name).ToLowerInvariant();
        ModpackExportItem Item(ModpackExportCategory category, bool selected = false, string? group = null, string? title = null) =>
            new(relative, size, category, title ?? name, group, selected);

        if (parts.Length == 1) return folder switch
        {
            "options.txt" or "optionsof.txt" => Item(GameSettings, selected: true),
            "optionsshaders.txt" => Item(ShaderPacks, group: "全局光影设置"),
            "command_history.txt" => Item(PersonalInfo, title: "命令历史 · " + name),
            "hotbar.nbt" => Item(PersonalInfo, title: "已保存的快捷栏 · " + name),
            "servers.dat" => Item(Servers),
            _ => null
        };
        if (parts.Length == 2 && folder == "mods")
        {
            if (extension == ".jar") return Item(EnabledMods, selected: true);
            if (name.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase)) return Item(DisabledMods);
            return null;
        }
        if (extension is ".jar" or ".exe" or ".dll" or ".com" or ".scr" or ".msi" or ".cmd" or ".bat" or ".ps1" or ".psm1"
            or ".lnk" or ".url" or ".vbs" or ".sh" or ".so" or ".dylib" || name.EndsWith(".jar.disabled", StringComparison.OrdinalIgnoreCase)) return null;
        if (folder == "screenshots") return ScreenshotFormats.Contains(extension) ? Item(Screenshots, title: relative["screenshots/".Length..]) : null;

        if (folder == "resourcepacks" || folder == "shaderpacks")
        {
            var category = folder == "resourcepacks" ? ResourcePacks : ShaderPacks;
            var packName = parts[offset + 1];
            if (parts.Length > offset + 2)
                return Item(category, group: stashed ? packName + "（已禁用）" : packName, title: string.Join('/', parts.Skip(offset + 2)));
            if (stashed) return null;
            if (IsPackArchive(name))
            {
                var archive = name.EndsWith(".disabled", StringComparison.OrdinalIgnoreCase) ? name[..^9] : name;
                return Item(category, group: category == ShaderPacks ? archive : null);
            }
            return category == ShaderPacks && extension == ".txt" ? Item(category, group: Path.GetFileNameWithoutExtension(name)) : null;
        }
        if (folder == "saves")
        {
            if (parts.Length < 3 || name.Equals("session.lock", StringComparison.OrdinalIgnoreCase)) return null;
            return Item(Worlds, group: parts[1], title: string.Join('/', parts.Skip(2)));
        }
        if (IsModpackMapData(relative))
        {
            // Preserve each map's world or server directory as a selectable group.
            var depth = folder switch { "journeymap" or "config" => 4, "xaero" => 3, _ => 2 };
            var count = Math.Min(depth, parts.Length - 1);
            return Item(MapsAndWaypoints, group: string.Join('/', parts.Take(count)), title: string.Join('/', parts.Skip(count)));
        }
        if (folder is "config" or "defaultconfigs" && size <= MaxConfigBytes && IsConfigExtension(extension) && !PrivateConfig.IsMatch(relative))
        {
            if (relative.Equals("config/iris.properties", StringComparison.OrdinalIgnoreCase)) return Item(ShaderPacks, group: "全局光影设置");
            return Item(ModConfiguration, selected: true, group: parts.Length > 2 ? string.Join('/', parts.Take(2)) : null);
        }
        return null;
    }

}
