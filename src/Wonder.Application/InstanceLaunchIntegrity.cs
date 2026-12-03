// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Text.Json;
using Wonder.Core;

namespace Wonder.Application;

public sealed partial class InstanceService
{
    private async Task<LaunchRequest?> VerifyOrRepairForLaunchAsync(LaunchRequest request, IGameIntegrityVerifier verifier,
        CancellationToken ct, Action<string> log)
    {
        var progress = new LaunchProgress<string>(ShowPreparationStage);
        string diagnosis;
        try
        {
            if (request.Instance.NativeConfigurationDiagnostic is { } diagnostic)
                throw new InvalidDataException(diagnostic);
            await verifier.VerifyAsync(request, progress, ct);
            return request;
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            ct.ThrowIfCancellationRequested();
            diagnosis = ex.Message;
            if (_repair is null || _confirmLaunchRepair is null)
                throw new InvalidDataException("游戏完整性校验未通过：" + diagnosis + "\n请在实例详情中运行「检查并修复」后重试。", ex);
        }

        log("游戏完整性校验未通过：" + diagnosis);
        ShowPreparationStage("正在等待确认是否修复 " + request.Instance.Name + "…");
        var consent = await _confirmLaunchRepair(request.Instance, diagnosis, ct);
        ct.ThrowIfCancellationRequested();
        if (!consent) return null;

        ShowPreparationStage("正在修复 " + request.Instance.Name + "…");
        log("已同意修复，正在处理启动所需文件。");
        long lastUpdate = -250;
        var repairProgress = new LaunchProgress<DownloadProgress>(value =>
        {
            var now = Environment.TickCount64;
            var previous = Interlocked.Read(ref lastUpdate);
            if (now - previous < 250 || Interlocked.CompareExchange(ref lastUpdate, now, previous) != previous) return;
            ShowPreparationStage("正在修复 · " + value.Stage +
                (value.TotalFiles > 0 ? $"（{value.CompletedFiles}/{value.TotalFiles}）" : ""));
        });
        var instance = request.Instance;
        InstanceRepairResult result;
        try { result = await RepairRegisteredInstanceAsync(instance.Id, repairProgress, ct, instance); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or
            HttpRequestException or TimeoutException or InvalidOperationException)
        {
            ct.ThrowIfCancellationRequested();
            throw new InvalidOperationException("实例修复未完成：" + ex.Message, ex);
        }
        ct.ThrowIfCancellationRequested();
        foreach (var note in result.Notes) log(note);
        if (result.NeedsAttention)
            throw new InvalidDataException("仍有项目需要手动处理，已停止此次启动。\n" + string.Join(Environment.NewLine, result.Notes));

        if (instance.NativeConfigurationDiagnostic is not null) instance = Require(Catalog, instance.Id);
        if (result.JavaPath is { } java)
        {
            instance = instance with { Overrides = instance.Overrides with { JavaPath = java } };
            log("本次启动使用修复找到的 Java：" + java);
        }
        request = request with { Instance = instance };
        ShowPreparationStage("修复完成，正在重新校验游戏完整性…");
        log("修复完成，正在重新校验。");
        try { await verifier.VerifyAsync(request, progress, ct); }
        catch (Exception ex) when (ex is IOException or InvalidDataException or JsonException or UnauthorizedAccessException)
        {
            ct.ThrowIfCancellationRequested();
            throw new InvalidDataException("修复后校验仍未通过：" + ex.Message, ex);
        }
        return request;
    }

    private void ShowPreparationStage(string stage)
    {
        StatusMessage = stage;
        Notify();
    }

    // Inline reporting prevents a queued progress update from replacing a later launch phase.
    private sealed class LaunchProgress<T>(Action<T> report) : IProgress<T>
    {
        public void Report(T value) => report(value);
    }
}
