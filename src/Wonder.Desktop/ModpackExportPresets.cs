// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wonder.Desktop;

internal sealed record ModpackExportPreset(string Name, string PackVersion, string[] Files, bool EmbedResources)
{
    [JsonRequired]
    public int FormatVersion { get; init; } = 1;
}

internal static class ModpackExportPresets
{
    private static readonly FilePickerFileType PresetType = new("Wonder 整合包导出配置") { Patterns = ["*.wonderpack.json", "*.json"] };
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false };
    private const int MaximumBytes = 16 * 1024 * 1024;

    internal static void AddButtons(Panel panel, Window owner, Func<ModpackExportPreset> snapshot,
        Action<ModpackExportPreset> apply, Action<string> status)
    {
        var busy = false;
        async Task ChooseAsync(bool save)
        {
            if (busy) return;
            busy = true;
            try
            {
                if (save)
                {
                    using var file = await owner.StorageProvider.SaveFilePickerAsync(new() { Title = "保存整合包导出配置",
                        SuggestedFileName = "整合包导出.wonderpack.json", DefaultExtension = "json", FileTypeChoices = [PresetType], ShowOverwritePrompt = true });
                    if (!owner.IsVisible || file?.TryGetLocalPath() is not { } path) return;
                    await SaveAsync(path, snapshot());
                    status("已保存导出配置。");
                }
                else
                {
                    using var file = (await owner.StorageProvider.OpenFilePickerAsync(new() { Title = "读取整合包导出配置",
                        AllowMultiple = false, FileTypeFilter = [PresetType] })).FirstOrDefault();
                    if (file?.TryGetLocalPath() is not { } path) return;
                    var preset = await LoadAsync(path);
                    if (!owner.IsVisible) return;
                    apply(preset);
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException or NotSupportedException)
            { if (owner.IsVisible) status("导出配置操作未完成：" + ex.Message); }
            finally { busy = false; }
        }
        panel.Children.Add(PageStyles.Button("读取配置", "读取整合包导出配置", () => UiOperation.Start(() => ChooseAsync(false))));
        panel.Children.Add(PageStyles.Button("保存配置", "保存整合包导出配置", () => UiOperation.Start(() => ChooseAsync(true))));
    }

    internal static async Task SaveAsync(string path, ModpackExportPreset preset)
    {
        Validate(preset);
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                await JsonSerializer.SerializeAsync(stream, preset, Json);
                if (stream.Length > MaximumBytes) throw new InvalidDataException("导出配置超过 16 MiB。");
            }
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }

    internal static async Task<ModpackExportPreset> LoadAsync(string path)
    {
        await using var stream = File.OpenRead(path);
        if (stream.Length > MaximumBytes) throw new InvalidDataException("导出配置超过 16 MiB。");
        var preset = await JsonSerializer.DeserializeAsync<ModpackExportPreset>(stream, Json)
            ?? throw new InvalidDataException("导出配置为空。");
        Validate(preset);
        return preset;
    }

    private static void Validate(ModpackExportPreset preset)
    {
        if (preset.FormatVersion != 1 || preset.Name is not { Length: <= 150 } || preset.PackVersion is not { Length: <= 150 } || preset.Files is null)
            throw new InvalidDataException("无法读取整合包导出配置的版本或基本信息。");
        foreach (var path in preset.Files)
            if (string.IsNullOrEmpty(path) || path.Contains('\\') || path.Contains(':') || path.Any(char.IsControl) ||
                path.Split('/').Any(part => part is "" or "." or ".."))
                throw new InvalidDataException("导出配置中含有无效的相对路径。");
    }
}
