// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
namespace Wonder.Core;

public sealed record LocalModpackPreview(string Path, string Sha512, ResourceProvider Format, string Name, string Version,
    string Minecraft, string Loader, string? LoaderVersion, int Downloads, int Overrides, IReadOnlyList<string> Contents, IReadOnlyList<string> OptionalFiles)
{
    public ResourceInstallRequest Install(string name, string target, string? java, IEnumerable<string>? selectedOptional = null)
    {
        var id = "local-" + Sha512;
        var project = new ResourceProject(id, Name, "", DownloadResourceKind.Modpack) { Provider = Format };
        var version = new ResourceVersion(id, id, Name, Version, [Minecraft], [Loader], [], []);
        return new(project, version, target, Minecraft, Loader, name, java)
            { LocalArchivePath = Path, LocalArchiveSha512 = Sha512, InstallInCollection = true,
                LocalOptionalFiles = selectedOptional?.Intersect(OptionalFiles, StringComparer.Ordinal).ToArray() ?? [] };
    }
}

public enum ModpackExportCategory
{
    GameSettings, PersonalInfo, EnabledMods, DisabledMods, ModConfiguration, MapsAndWaypoints,
    ResourcePacks, ShaderPacks, Screenshots, Servers, Worlds
}

public sealed record ModpackExportItem(string RelativePath, long Size, ModpackExportCategory Category,
    string Title, string? Group, bool SelectedByDefault)
{
    public bool IsMod => Category is ModpackExportCategory.EnabledMods or ModpackExportCategory.DisabledMods;
}
