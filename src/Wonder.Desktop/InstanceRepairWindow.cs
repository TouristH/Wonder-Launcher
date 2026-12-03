// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Wonder.Application;
using Wonder.Core;

namespace Wonder.Desktop;

internal sealed class InstanceRepairWindow : Window, IProgress<DownloadProgress>
{
    private readonly InstanceService _service;
    private readonly GameInstance _instance;
    private readonly TextBlock _status = PageStyles.Hint("正在读取版本信息…");
    private readonly TextBlock _result = PageStyles.Hint("");
    private readonly Button _useJava;
    private readonly Button _dismiss;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private readonly CancellationTokenSource _cancel = new();
    private DownloadProgress? _latest;
    private string? _javaPath;
    private bool _running = true;

    private InstanceRepairWindow(InstanceService service, GameInstance instance)
    {
        _service = service;
        _instance = instance;
        Title = "检查并修复 · " + instance.Name;
        Width = 560; Height = 360; MinWidth = 400; MinHeight = 260;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        PageStyles.ApplyWindowTheme(this);
        WonderMark.ApplyIcon(this);
        _dismiss = PageStyles.Button("取消修复", "取消或关闭实例修复", CancelOrClose);
        _useJava = PageStyles.Button("为此实例使用该 Java", "应用修复后的 Java", () => UiOperation.Start(UseJavaAsync));
        _useJava.IsVisible = false;
        AutomationProperties.SetName(_status, "实例修复状态");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        _result.TextWrapping = TextWrapping.Wrap;
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto"), Margin = new Thickness(20), RowSpacing = 10 };
        layout.Children.Add(PageStyles.DialogTitle(instance.Name));
        Grid.SetRow(_status, 1); layout.Children.Add(_status);
        var scroll = new ScrollViewer { Content = _result };
        Grid.SetRow(scroll, 2); layout.Children.Add(scroll);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { _useJava, _dismiss } };
        Grid.SetRow(actions, 3); layout.Children.Add(actions);
        Content = layout;
        _timer.Tick += (_, _) =>
        {
            if (!_cancel.IsCancellationRequested && Interlocked.Exchange(ref _latest, null) is { } report)
                _status.Text = report.Stage + (report.TotalFiles > 0 ? $" · {report.CompletedFiles}/{report.TotalFiles}" : "");
        };
        Opened += (_, _) => UiOperation.Start(RunAsync);
        Closed += (_, _) => { if (_running) _cancel.Cancel(); };
    }

    internal static Task ShowAsync(Window owner, InstanceService service, GameInstance instance) =>
        new InstanceRepairWindow(service, instance) { FontFamily = owner.FontFamily }.ShowDialog(owner);

    void IProgress<DownloadProgress>.Report(DownloadProgress value) => Interlocked.Exchange(ref _latest, value);

    private void CancelOrClose()
    {
        if (!_running) { Close(); return; }
        _cancel.Cancel();
        _dismiss.IsEnabled = false;
        _status.Text = "正在取消…";
    }

    private async Task RunAsync()
    {
        _timer.Start();
        try
        {
            var repaired = await _service.RepairAsync(_instance.Id, this, _cancel.Token);
            if (!IsVisible) return;
            _status.Text = repaired.NeedsAttention ? "仍有项目需要手动处理" : "检查结束";
            _result.Text = string.Join(Environment.NewLine, repaired.Notes);
            _javaPath = repaired.JavaPath;
            if (_javaPath is not null)
            {
                _result.Text += "\n原设置中的 Java 无法使用。可为此实例选用：" + _javaPath;
                _useJava.IsVisible = true;
            }
        }
        catch (OperationCanceledException) when (_cancel.IsCancellationRequested) { _status.Text = "已取消修复。"; }
        catch (Exception ex) { _status.Text = "修复未完成"; _result.Text = ex.Message; }
        finally
        {
            _running = false;
            _timer.Stop();
            _cancel.Dispose();
            _dismiss.Content = "关闭";
            _dismiss.IsEnabled = true;
            _dismiss.IsCancel = true;
        }
    }

    private async Task UseJavaAsync()
    {
        if (_javaPath is null || !_useJava.IsEnabled) return;
        _useJava.IsEnabled = false;
        var error = await _service.UpdateInstanceAsync(_instance, _instance.Name, _instance.Overrides with { JavaPath = _javaPath });
        _status.Text = error ?? "已为此实例保存 Java 路径。";
        _useJava.IsVisible = error is not null;
        _useJava.IsEnabled = true;
    }
}
