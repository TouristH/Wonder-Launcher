// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Wonder.Workspace;

public sealed record WorkspacePresetApplication(string Id, string DefinitionId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? LocalApplicationId = null);

public sealed record WorkspacePresetArea(string Title, IReadOnlyList<string> ApplicationReferences);

public sealed record WorkspacePresetAppearance(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LauncherTheme? Theme = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AccentColor? Accent = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] InterfaceStyle? InterfaceStyle = null)
{
    internal void Validate()
    {
        if (Theme is null && Accent is null && InterfaceStyle is null ||
            Theme is { } theme && !Enum.IsDefined(theme) || Accent is { } accent && !Enum.IsDefined(accent) ||
            InterfaceStyle is { } style && !Enum.IsDefined(style))
            throw new InvalidDataException("预设的外观配置为空或包含无效的主题、强调色或界面风格。");
    }

    public LauncherSettings ApplyTo(LauncherSettings current)
    {
        Validate();
        return current with { Theme = Theme ?? current.Theme, Accent = Accent ?? current.Accent,
            InterfaceStyle = InterfaceStyle ?? current.InterfaceStyle };
    }
}

/// <summary>A portable layout and its referenced applications. Application contents stay in the local library.</summary>
public sealed class WorkspacePreset
{
    private sealed record Envelope([property: JsonNumberHandling(JsonNumberHandling.Strict)] int Version,
        string Name, LayoutNode? Root, WorkspacePresetApplication[] Applications,
        [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] JsonElement Appearance = default);

    private static readonly JsonSerializerOptions JsonOptions = new(WorkspaceStore.JsonOptions)
    {
        PropertyNameCaseInsensitive = false,
        RespectRequiredConstructorParameters = true,
        Converters =
        {
            new JsonStringEnumConverter<LauncherTheme>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new JsonStringEnumConverter<AccentColor>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new JsonStringEnumConverter<InterfaceStyle>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        }
    };
    private readonly Envelope data;

    private WorkspacePreset(Envelope data, WorkspacePresetAppearance? appearance)
    {
        this.data = data;
        Appearance = appearance;
        Applications = Array.AsReadOnly(data.Applications);
        Areas = new WorkspaceDocument { Root = data.Root }.Areas.Select(area => new WorkspacePresetArea(
            area.Title, area.Components.Select(item => item.ApplicationId!).ToArray())).ToArray();
    }

    public string Name => data.Name;
    public WorkspacePresetAppearance? Appearance { get; }
    public IReadOnlyList<WorkspacePresetApplication> Applications { get; }
    public IReadOnlyList<WorkspacePresetArea> Areas { get; }

    public static WorkspacePreset Capture(string name, WorkspaceDocument document, bool includeLocalApplicationIds = false,
        WorkspacePresetAppearance? appearance = null)
    {
        ArgumentNullException.ThrowIfNull(document);
        ValidateName(name);
        appearance?.Validate();
        if (document.Version == 1)
            throw new InvalidDataException("导出预设前需要完成旧版工作区坐标转换。");
        WorkspaceStore.Validate(document, validateApplicationState: false);
        var references = new Dictionary<string, WorkspacePresetApplication>(StringComparer.Ordinal);
        var root = WorkspaceStore.CopyLayout(document.Root, newIds: true, applicationId: Reference);
        var visual = appearance is null ? default : JsonSerializer.SerializeToElement(appearance, JsonOptions);
        return new WorkspacePreset(new Envelope(appearance is null ? 1 : 2, name, root, references.Values.ToArray(), visual), appearance);

        string Reference(ComponentItem shortcut)
        {
            if (shortcut.ApplicationId is not { } sourceId)
                throw new InvalidDataException("导出预设前需要绑定工作区快捷方式。");
            if (!references.TryGetValue(sourceId, out var reference))
            {
                reference = new WorkspacePresetApplication($"app-{references.Count + 1}", shortcut.DefinitionId,
                    includeLocalApplicationIds ? sourceId : null);
                references.Add(sourceId, reference);
            }
            return reference.Id;
        }
    }

    public byte[] ToUtf8Json()
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(data, JsonOptions);
        ValidateLength(json.Length);
        return json;
    }

    public static async Task<WorkspacePreset> ReadAsync(Stream input)
    {
        if (input.CanSeek) ValidateLength(input.Length - input.Position);
        using var data = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int read;
        while ((read = await input.ReadAsync(buffer).ConfigureAwait(false)) != 0)
        {
            ValidateLength(data.Length + read);
            data.Write(buffer, 0, read);
        }
        return Parse(data.GetBuffer().AsSpan(0, (int)data.Length));
    }

    public async Task SaveAsync(string path)
    {
        var bytes = ToUtf8Json();
        var temporary = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, $".wonder-preset-{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllBytesAsync(temporary, bytes).ConfigureAwait(false);
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }

    public static WorkspacePreset Parse(ReadOnlySpan<byte> json)
    {
        ValidateLength(json.Length);
        try
        {
            var data = JsonSerializer.Deserialize<Envelope>(json, JsonOptions);
            if (data is not { Applications.Length: <= 1024 })
                throw new InvalidDataException("预设版本或应用引用表无效。");
            WorkspacePresetAppearance? appearance = null;
            if (data.Version == 2 && data.Appearance.ValueKind == JsonValueKind.Object)
            {
                appearance = data.Appearance.Deserialize<WorkspacePresetAppearance>(JsonOptions)!;
                appearance.Validate();
                if (!JsonElement.DeepEquals(data.Appearance, JsonSerializer.SerializeToElement(appearance, JsonOptions)))
                    throw new InvalidDataException("预设外观字段需要使用有效的名称与取值。");
            }
            else if (data.Version != 1 || data.Appearance.ValueKind != JsonValueKind.Undefined)
                throw new InvalidDataException("预设版本与外观配置不匹配。");
            ValidateName(data.Name);
            var template = new WorkspaceDocument { Root = data.Root };
            var localIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var reference in data.Applications)
            {
                if (reference is null || reference.LocalApplicationId is { } id &&
                    (string.IsNullOrWhiteSpace(id) || id.Length > 80 || !localIds.Add(id)))
                    throw new InvalidDataException("预设中的本机应用关联无效。");
                template.Library.Add(new ComponentItem { Id = reference.Id, DefinitionId = reference.DefinitionId });
            }
            WorkspaceStore.Validate(template);
            var used = template.Areas.SelectMany(area => area.Components).Select(item => item.ApplicationId).ToHashSet(StringComparer.Ordinal);
            if (used.Contains(null) || used.Count != template.Library.Count)
                throw new InvalidDataException("预设包含缺失或未使用的应用引用。");
            return new WorkspacePreset(data, appearance);
        }
        catch (JsonException error)
        {
            throw new InvalidDataException("预设文件的结构或字段无效。", error);
        }
    }

    /// <summary>Builds a replacement document without changing the current layout or library. Explicit bindings map reference IDs to local application IDs.</summary>
    public WorkspaceDocument Prepare(WorkspaceDocument current, IReadOnlyDictionary<string, string>? bindings = null,
        bool useLocalAssociations = true)
    {
        ArgumentNullException.ThrowIfNull(current);
        var candidate = new WorkspaceDocument { Library = [.. current.Library] };
        var local = current.Library.ToDictionary(item => item.Id, StringComparer.Ordinal);
        var resolved = new Dictionary<string, string>(StringComparer.Ordinal);
        var assigned = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reference in Applications)
        {
            ComponentItem? application = null;
            if (bindings is not null && bindings.TryGetValue(reference.Id, out var selectedId))
            {
                if (selectedId is null || !local.TryGetValue(selectedId, out application) || application.DefinitionId != reference.DefinitionId)
                    throw new InvalidDataException("所选应用不存在或与预设要求的定义不同。");
            }
            else if (useLocalAssociations && reference.LocalApplicationId is { } id && local.TryGetValue(id, out var associated) &&
                     associated.DefinitionId == reference.DefinitionId)
                application = associated;

            application ??= candidate.CreateApplication(reference.DefinitionId);
            if (!assigned.Add(application.Id))
                throw new InvalidDataException("预设内的独立引用须绑定到不同应用。");
            resolved.Add(reference.Id, application.Id);
        }
        if (bindings is not null && bindings.Keys.Any(id => !resolved.ContainsKey(id)))
            throw new InvalidDataException("选定的应用绑定包含未知预设引用。");

        candidate.Root = WorkspaceStore.CopyLayout(data.Root, newIds: true, applicationId: item => resolved[item.ApplicationId!]);
        candidate.EnsureLibrary();
        candidate.Version = candidate.StorageVersion;
        WorkspaceStore.Validate(candidate);
        return candidate;
    }

    private static void ValidateName(string? name)
    {
        if (string.IsNullOrWhiteSpace(name) || name.Length > 120)
            throw new InvalidDataException("预设名称应为 1 至 120 个字符。");
    }

    private static void ValidateLength(long bytes)
    {
        if (bytes > WorkspaceStore.MaximumFileBytes)
            throw new InvalidDataException("预设超过 2 MiB 限制。");
    }
}
