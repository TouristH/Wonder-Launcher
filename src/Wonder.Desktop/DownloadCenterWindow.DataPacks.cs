// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia.Controls;
using Wonder.Core;

namespace Wonder.Desktop;

internal sealed partial class DownloadCenterWindow
{
    private readonly ComboBox _worldPicker = Choice("目标存档");
    private Control _worldField = null!;
    private IReadOnlyList<InstanceContent> _worlds = [];
    private CancellationTokenSource? _worldRequest;
    private (string Instance, string Directory)? _worldContext;
    private string _worldNotice = "";
    private bool _changingWorlds;
    private InstanceContent? SelectedWorld => _worldPicker.SelectedIndex >= 0 && _worldPicker.SelectedIndex < _worlds.Count
        ? _worlds[_worldPicker.SelectedIndex] : null;
    private string WorldNotice => SelectedWorld is { } world ? $"将安装到 saves/{world.FileName}/datapacks。" : _worldNotice;

    private Control BuildWorldField()
    {
        _worldPicker.PlaceholderText = "选择要安装数据包的存档";
        _worldPicker.SelectionChanged += (_, _) => { if (!_changingWorlds) UpdateResourceInstall(); };
        var refresh = ActionButton("刷新存档", () =>
        {
            if (SelectedResourceTarget is { } instance) { EnsureWorlds(instance, refresh: true); UpdateResourceInstall(); }
        });
        _worldField = Field("目标存档", Pair(_worldPicker, refresh, "*,10,Auto"));
        _worldField.IsVisible = false;
        return _worldField;
    }

    private void ResetWorlds()
    {
        _worldContext = null;
        _worldRequest?.Cancel();
        SetWorlds([], null);
    }

    private void EnsureWorlds(GameInstance instance, bool refresh = false)
    {
        var context = (instance.Id, instance.EffectiveSettings.GameDirectory ?? instance.DefaultGameDirectory);
        if (!refresh && context == _worldContext) return;
        var previous = context == _worldContext ? SelectedWorld : null;
        _worldContext = context;
        _worldRequest?.Cancel();
        SetWorlds([], null);
        _worldNotice = "正在读取实例的存档…";
        var request = _worldRequest = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        UiOperation.Start(LoadAsync, () => _closed);
        async Task LoadAsync()
        {
            try
            {
                var worlds = await _instances.ReadDataPackWorldsAsync(instance.Id, request.Token);
                if (_closed || request.IsCancellationRequested) return;
                SetWorlds(worlds, previous);
                _worldNotice = worlds.Count == 0
                    ? "此实例没有可安装数据包的存档。请在游戏中创建世界后刷新存档，或选择仅下载文件。"
                    : "请选择要安装数据包的存档。";
            }
            catch (OperationCanceledException) when (request.IsCancellationRequested) { }
            catch (Exception error)
            {
                if (_closed || request.IsCancellationRequested) return;
                _worldNotice = "读取存档失败，可点击刷新存档重试：" + error.Message;
            }
            finally
            {
                if (ReferenceEquals(_worldRequest, request))
                {
                    _worldRequest = null;
                    if (!_closed && !request.IsCancellationRequested) UpdateResourceInstall();
                }
                request.Dispose();
            }
        }
    }

    private void SetWorlds(IReadOnlyList<InstanceContent> worlds, InstanceContent? previous)
    {
        _changingWorlds = true;
        try
        {
            _worlds = worlds;
            _worldPicker.ItemsSource = worlds.Select(world => world.Title == world.FileName ? world.Title : $"{world.Title} · {world.FileName}").ToArray();
            _worldPicker.SelectedIndex = previous is null ? -1 :
                worlds.ToList().FindIndex(world => world.FileName == previous.FileName && DataPackWorldTarget.From(previous).Matches(world.FileSystemIdentity, world.CreatedAt));
            _worldPicker.IsEnabled = worlds.Count > 0;
        }
        finally { _changingWorlds = false; }
    }
}
