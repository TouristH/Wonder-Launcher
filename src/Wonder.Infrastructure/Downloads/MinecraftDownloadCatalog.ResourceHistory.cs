// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Wonder.Application;
using Wonder.Core;

namespace Wonder.Infrastructure;

public sealed partial class MinecraftDownloadCatalog
{
    private sealed record SavedChange(string Path, string? Before, string? After);
    private sealed record UpdateHistory(string OldVersion, string NewVersion, string? Parent, IReadOnlyList<SavedChange> Files);

    private static string? ReadHead(string root) => ReadMarker(root, "head");
    private static string? ReadMarker(string root, string name)
    {
        var path = SafePath(root, UpdateDirectory + "/" + name);
        if (!File.Exists(path)) return null;
        var id = File.ReadAllText(path);
        if (!Guid.TryParseExact(id, "N", out _)) throw new InvalidDataException("版本还原记录无效。");
        return id;
    }
    private static void WriteMarker(string root, string name, string? id)
    {
        var path = SafePath(root, UpdateDirectory + "/" + name);
        if (id is null) { File.Delete(path); return; }
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllText(temporary, id); File.Move(temporary, path, true); }
        finally { File.Delete(temporary); }
    }
    private static string HistoryPath(string root, string id, string suffix) => SafePath(root, $"{UpdateDirectory}/history/{id}/{suffix}");

    public async Task<ResourceUpdatePlan> PreviewRollbackAsync(GameInstance instance, CancellationToken ct)
    {
        var root = EffectiveRoot(instance);
        var head = ReadHead(root);
        var pending = ReadMarker(root, "pending");
        var id = pending ?? head ?? throw new InvalidOperationException("此实例没有可还原的更新记录。");
        await using var stream = File.OpenRead(HistoryPath(root, id, "journal.json"));
        var journal = await JsonSerializer.DeserializeAsync<UpdateHistory>(stream, cancellationToken: ct);
        if (journal?.Files is null || journal.Files.Count > 200000 || journal.Parent is not null && !Guid.TryParseExact(journal.Parent, "N", out _))
            throw new InvalidDataException("版本还原清单无效。");
        var writes = new List<UpdateWrite>();
        var display = new List<ResourceUpdateChange>();
        var conflict = false;
        byte[]? mergedSettings = null;
        foreach (var (item, index) in journal.Files.Select((item,index) => (item,index)).Reverse())
        {
            ct.ThrowIfCancellationRequested();
            if (PlayerData(item.Path))
            {
                // Older update histories could include command history or waypoints.
                display.Add(new(item.Path, "保留玩家数据"));
                continue;
            }
            if (item.Path.StartsWith(UpdateDirectory + "/", StringComparison.OrdinalIgnoreCase) &&
                !(item.Path == UpdateDirectory + "/pack.json" || System.Text.RegularExpressions.Regex.IsMatch(item.Path, @"^\.wonder-updates/mod-[A-F0-9]{64}\.json$")))
                throw new InvalidDataException("还原记录包含无效的管理文件。");
            var actual = await ContentHash(SafePath(root, item.Path), ct);
            if (actual == item.Before) continue;
            if (actual != item.After)
            {
                if (item.Path == WonderInstanceConfigurationStore.FileName && item.Before is not null && actual is not null)
                {
                    var before = HistoryPath(root, id, index + ".before");
                    var after = HistoryPath(root, id, "runtime-after.json");
                    if (await ContentHash(before, ct) != item.Before || await ContentHash(after, ct) != item.After)
                        throw new InvalidDataException("原启动版本的配置快照缺失或已损坏。");
                    var live = JsonNode.Parse(await File.ReadAllBytesAsync(SafePath(root, item.Path), ct))!.AsObject();
                    var old = JsonNode.Parse(await File.ReadAllBytesAsync(before, ct))!.AsObject();
                    var updated = JsonNode.Parse(await File.ReadAllBytesAsync(after, ct))!.AsObject();
                    string[] versionFields = ["versionId", "gameVersion", "modLoaders"];
                    if (JsonNode.DeepEquals(live["id"], updated["id"]) && versionFields.All(key => JsonNode.DeepEquals(live[key], updated[key])))
                    {
                        foreach (var key in versionFields) live[key] = old[key]?.DeepClone();
                        mergedSettings = JsonSerializer.SerializeToUtf8Bytes(live);
                        writes.Add(new(item.Path, actual, Convert.ToHexString(SHA256.HashData(mergedSettings)), null));
                        display.Add(new(item.Path, "还原启动版本，保留当前实例设置"));
                        continue;
                    }
                    if (JsonNode.DeepEquals(live["id"], old["id"]) && versionFields.All(key => JsonNode.DeepEquals(live[key], old[key]))) continue;
                }
                if (Config(item.Path)) display.Add(new(item.Path, "保留更新后的配置修改"));
                else { conflict = true; display.Add(new(item.Path, "冲突：更新后文件有变动")); }
                continue;
            }
            var source = item.Before is null ? null : HistoryPath(root, id, index + ".before");
            if (source is not null && await ContentHash(source, ct) != item.Before) throw new InvalidDataException("更新前的文件快照缺失或已损坏：" + item.Path);
            writes.Add(new(item.Path, item.After, item.Before, source));
            if (!item.Path.StartsWith(UpdateDirectory + "/", StringComparison.OrdinalIgnoreCase))
                display.Add(new(item.Path, item.Before is null ? "移除更新新增文件" : "还原旧版文件"));
        }
        var temporary = Directory.CreateTempSubdirectory("Wonder-update-restore-").FullName;
        if (mergedSettings is not null)
        {
            var path = Path.Combine(temporary, "runtime-settings.json");
            try { await File.WriteAllBytesAsync(path, mergedSettings, ct); }
            catch { Directory.Delete(temporary, true); throw; }
            var index = writes.FindIndex(change => change.Path == WonderInstanceConfigurationStore.FileName);
            writes[index] = writes[index] with { Source = path };
        }
        return new UpdatePlan(temporary, this)
        {
            InstanceId = instance.Id, GameDirectory = root, OldVersion = journal.NewVersion, NewVersion = journal.OldVersion,
            Changes = display, Writes = writes, CanApply = !conflict, Head = head, Rollback = true, Parent = journal.Parent, RestoreId = id
        };
    }

    public async Task ApplyAsync(ResourceUpdatePlan preview, CancellationToken ct)
    {
        if (preview is not UpdatePlan plan || !ReferenceEquals(this, plan.Owner) || !plan.CanApply)
            throw new InvalidOperationException("更新计划不可执行，请重新预览。");
        var root = plan.GameDirectory;
        Directory.CreateDirectory(SafePath(root, UpdateDirectory));
        using var guard = new FileStream(SafePath(root, UpdateDirectory + "/lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var pending = ReadMarker(root, "pending");
        if (ReadHead(root) != plan.Head || pending is not null && pending != plan.RestoreId)
            throw new IOException("更新记录已经改变，请重新预览。");
        foreach (var change in plan.Writes)
        {
            if (await ContentHash(SafePath(root, change.Path), ct) != change.Before) throw new IOException("文件在预览后已改变：" + change.Path);
            if (change.Source is not null && await ContentHash(change.Source, ct) != change.After) throw new IOException("待写入的文件已改变：" + change.Path);
        }
        if (plan.Rollback)
        {
            WriteMarker(root, "pending", plan.RestoreId);
            foreach (var change in plan.Writes) await Publish(root, change, ct);
            WriteMarker(root, "head", plan.Parent);
            WriteMarker(root, "pending", null);
            // Earlier snapshots remain reachable through the parent. This snapshot is consumed.
            var consumed = Path.GetDirectoryName(HistoryPath(root, plan.RestoreId!, "journal.json"))!;
            try { Directory.Delete(consumed, true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            return;
        }
        var id = Guid.NewGuid().ToString("N");
        var journal = new UpdateHistory(plan.OldVersion, plan.NewVersion, plan.Head,
            plan.Writes.Select(change => new SavedChange(change.Path, change.Before, change.After)).ToArray());
        var metadata = HistoryPath(root, id, "journal.json");
        var directory = Directory.CreateDirectory(Path.GetDirectoryName(metadata)!).FullName;
        var applied = 0;
        var recorded = false;
        try
        {
            for (var i = 0; i < plan.Writes.Count; i++)
            {
                var change = plan.Writes[i];
                if (change.Before is null) continue;
                var destination = HistoryPath(root, id, i + ".before");
                await CopyChecked(SafePath(root, change.Path), destination, change.Before, ct);
                if (change.Path == WonderInstanceConfigurationStore.FileName)
                    await CopyChecked(change.Source!, HistoryPath(root, id, "runtime-after.json"), change.After!, ct);
            }
            await File.WriteAllBytesAsync(metadata, JsonSerializer.SerializeToUtf8Bytes(journal), ct);
            WriteMarker(root, "pending", id);
            recorded = true;
            foreach (var change in plan.Writes) { await Publish(root, change, ct); applied++; }
            WriteMarker(root, "head", id);
            WriteMarker(root, "pending", null);
        }
        catch
        {
            for (var i = applied - 1; i >= 0; i--)
            {
                var change = plan.Writes[i];
                var source = change.Before is null ? null : HistoryPath(root, id, i + ".before");
                await Publish(root, new(change.Path, change.After, change.Before, source), CancellationToken.None);
            }
            if (recorded) { WriteMarker(root, "head", plan.Head); WriteMarker(root, "pending", null); }
            Directory.Delete(directory, true);
            throw;
        }
    }

    private static async Task CopyChecked(string file, string destination, string expected, CancellationToken ct)
    {
        await using (var input = File.OpenRead(file))
        await using (var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            await input.CopyToAsync(output, ct);
        if (await ContentHash(destination, ct) != expected) throw new IOException("文件在准备期间已改变：" + file);
    }

    private static async Task Publish(string root, UpdateWrite change, CancellationToken ct)
    {
        var path = SafePath(root, change.Path);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".update";
        try
        {
            if (change.Source is not null) await CopyChecked(change.Source, temporary, change.After!, ct);
            if (await ContentHash(SafePath(root, change.Path), ct) != change.Before) throw new IOException("文件在更新期间已改变：" + change.Path);
            ct.ThrowIfCancellationRequested();
            if (change.Source is null) File.Delete(path);
            else File.Move(temporary, path, change.Before is not null);
        }
        finally { File.Delete(temporary); }
    }
}
