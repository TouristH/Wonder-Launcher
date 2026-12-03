// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Wonder.Core;
using static Wonder.Infrastructure.LocalFiles;

namespace Wonder.Infrastructure;

public sealed partial class MinecraftDownloadCatalog
{
    public async Task<IReadOnlyList<ResourceCategory>> GetResourceCategoriesAsync(ResourceProvider provider, DownloadResourceKind kind,
        DownloadOptions options, CancellationToken ct = default)
    {
        options.Validate();
        if (!Enum.IsDefined(provider) || !Enum.IsDefined(kind)) throw new ArgumentException("资源平台或类型无效。");
        var categories = new List<ResourceCategory>();
        if (provider == ResourceProvider.CurseForge)
        {
            var (classId, _) = CurseForgeClass(kind);
            var data = await GetCurseForgeDataAsync(FormattableString.Invariant($"/categories?gameId={CurseForgeMinecraftId}&classId={classId}"), ct);
            foreach (var item in data.Items())
            {
                if (item.Get("isClass").Boolean() == true || item.Get("classId").Number() is { } other && other != classId ||
                    item.Get("id").Number() is not > 0 || NonEmpty(item.Get("name").Text()) is not { } name) continue;
                var id = CurseForgeId(item.Get("id"));
                categories.Add(new(id, ResourceCategoryName(item.Get("slug").Text() ?? name, name)));
            }
        }
        else
        {
            var data = await GetJson($"{Modrinth}/tag/category", options, ct);
            var type = ResourceType(kind);
            foreach (var item in data.Items())
            {
                // Modrinth v2 assigns data packs the mod category vocabulary.
                var owner = item.Get("project_type").Text();
                if (owner != type && !(kind == DownloadResourceKind.DataPack && owner == "mod")) continue;
                if (NonEmpty(item.Get("name").Text()) is { } name) categories.Add(new(name, ResourceCategoryName(name, name)));
            }
        }
        return categories.DistinctBy(category => category.Id, StringComparer.Ordinal)
            .OrderBy(category => category.Name, StringComparer.CurrentCultureIgnoreCase).ToArray();
    }
}
