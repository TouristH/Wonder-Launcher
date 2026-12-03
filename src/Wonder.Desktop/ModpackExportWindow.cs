// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Wonder.Core;
using Wonder.Infrastructure;

namespace Wonder.Desktop;

internal sealed class ModpackExportWindow : Window
{
    private readonly MinecraftDownloadCatalog _catalog;
    private readonly DownloadOptions _options;
    private readonly GameInstance _instance;
    private readonly Func<string, Task<string?>> _pickDestination;
    private readonly TextBox _name = new() { MaxLength = 150 };
    private readonly TextBox _version = new() { MaxLength = 150, Text = "1.0.0" };
    private readonly ComboBox _mode = new() { ItemsSource = new[] { "使用 Modrinth 下载引用", "打包有分发权限的资源文件" }, SelectedIndex = 0 };
    private readonly CheckBox _rights = new() { Content = "我有权随此整合包分发所选模组、资源包及光影文件", IsVisible = false };
    private readonly TextBlock _status = PageStyles.Hint();
    private readonly Button _export;
    private readonly Grid _form = new() { RowDefinitions = new("Auto,*,Auto"), RowSpacing = 12 };
    private readonly CancellationTokenSource _cancel = new();
    private readonly CancellationToken _token;
    private ModpackExportSelection? _selection;
    private bool _busy, _closed;

    internal ModpackExportWindow(MinecraftDownloadCatalog catalog, DownloadOptions options, GameInstance instance,
        Func<string, Task<string?>>? pickDestination = null)
    {
        _catalog = catalog; _options = options; _instance = instance; _pickDestination = pickDestination ?? PickDestination;
        _token = _cancel.Token;
        Title = "导出整合包 · " + instance.Name; Width = 840; Height = 700; MinWidth = 510; MinHeight = 430;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        PageStyles.ApplyWindowTheme(this); WonderMark.ApplyIcon(this);
        var frame = new Grid { RowDefinitions = new("Auto,*,Auto"), Margin = new Thickness(22, 16), RowSpacing = 12 };
        frame.Children.Add(PageStyles.DialogTitle("导出整合包"));
        var fields = new Grid { ColumnDefinitions = new("2*,*"), ColumnSpacing = 16 };
        _name.Text = instance.Name;
        AutomationProperties.SetName(_name, "整合包名称"); AutomationProperties.SetName(_version, "整合包版本");
        fields.Children.Add(PageStyles.Field("整合包名称", _name));
        var versionField = PageStyles.Field("整合包版本", _version);
        Grid.SetColumn(versionField, 1); fields.Children.Add(versionField);
        _form.Children.Add(fields); Grid.SetRow(_form, 1); frame.Children.Add(_form);

        var advanced = new StackPanel { Spacing = 8, Margin = new Thickness(4, 2, 4, 4) };
        AutomationProperties.SetName(_mode, "资源打包方式");
        AutomationProperties.SetName(_rights, "确认资源文件分发权限");
        var presets = new WrapPanel { Orientation = Orientation.Horizontal };
        ModpackExportPresets.AddButtons(presets, this, CapturePreset, ApplyPreset, message => Status(message));
        var modes = new WrapPanel();
        _mode.Margin = new Thickness(0, 0, 12, 4); modes.Children.Add(_mode); modes.Children.Add(presets);
        advanced.Children.Add(modes); advanced.Children.Add(_rights);
        var disclosure = new Expander { Header = "高级选项", Content = advanced, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(disclosure, "整合包导出高级选项");
        Grid.SetRow(disclosure, 2); _form.Children.Add(disclosure);

        var footer = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 12 };
        AutomationProperties.SetName(_status, "整合包导出状态");
        AutomationProperties.SetLiveSetting(_status, AutomationLiveSetting.Polite);
        _status.VerticalAlignment = VerticalAlignment.Center;
        var messages = new ScrollViewer { Content = _status, MaxHeight = 65 };
        footer.Children.Add(messages);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        var close = PageStyles.Button("关闭", "关闭整合包窗口", Close, new Thickness(0)); close.IsCancel = true;
        _export = PageStyles.Button("导出 .mrpack", "导出 .mrpack", () => UiOperation.Start(ExportAsync, () => _closed), new Thickness(0));
        _export.Background = Palette.Accent; _export.Foreground = Palette.OnAccent; _export.IsEnabled = false;
        actions.Children.Add(close); actions.Children.Add(_export); Grid.SetColumn(actions, 1); footer.Children.Add(actions);
        Grid.SetRow(footer, 2); frame.Children.Add(footer); Content = frame;

        _mode.SelectionChanged += (_, _) =>
        {
            _rights.IsChecked = false; _rights.IsVisible = _mode.SelectedIndex == 1; UpdateAvailability();
        };
        _rights.IsCheckedChanged += (_, _) => UpdateAvailability();
        _name.TextChanged += (_, _) => UpdateAvailability(); _version.TextChanged += (_, _) => UpdateAvailability();
        Opened += (_, _) => UiOperation.Start(LoadFilesAsync, () => _closed);
        Closed += (_, _) => { _closed = true; _cancel.Cancel(); _cancel.Dispose(); };
    }

    private async Task LoadFilesAsync()
    {
        Status("正在读取实例文件…"); _form.IsEnabled = false;
        try
        {
            var items = await Task.Run(() => MinecraftDownloadCatalog.ListModpackExportFiles(_instance, _token), _token);
            if (_closed) return;
            _selection = new ModpackExportSelection(_instance, items);
            Grid.SetRow(_selection, 1); _form.Children.Add(_selection);
            Status(""); _form.IsEnabled = true; UpdateAvailability();
        }
        catch (OperationCanceledException) when (_closed) { }
        catch (Exception error) { if (!_closed) Status(error.Message, true); }
    }

    internal ModpackExportPreset CapturePreset() =>
        new(_name.Text ?? "", _version.Text ?? "", _selection?.SelectedPaths().ToArray() ?? [], _mode.SelectedIndex == 1);

    internal void ApplyPreset(ModpackExportPreset preset)
    {
        _name.Text = preset.Name; _version.Text = preset.PackVersion;
        _selection?.RestoreSelection(preset.Files); _mode.SelectedIndex = preset.EmbedResources ? 1 : 0;
        _rights.IsChecked = false; UpdateAvailability();
        var matched = _selection?.SelectedCount ?? 0;
        var missing = preset.Files.Distinct(StringComparer.Ordinal).Count() - matched;
        Status(missing > 0 ? $"已匹配 {matched:N0} 个文件，当前实例缺少 {missing:N0} 个配置项。" : $"已匹配 {matched:N0} 个文件。");
    }

    private void UpdateAvailability() => _export.IsEnabled = _selection is not null && !_busy &&
        !string.IsNullOrWhiteSpace(_name.Text) && !string.IsNullOrWhiteSpace(_version.Text) && (_mode.SelectedIndex == 0 || _rights.IsChecked == true);

    private async Task<string?> PickDestination(string name)
    {
        using var target = await StorageProvider.SaveFilePickerAsync(new() { Title = "保存整合包", SuggestedFileName = Path.GetFileName(name) + ".mrpack",
            DefaultExtension = "mrpack", ShowOverwritePrompt = true, FileTypeChoices = [new("Modrinth 整合包") { Patterns = ["*.mrpack"] }] });
        return target?.TryGetLocalPath();
    }

    private async Task ExportAsync()
    {
        if (_selection is null || !_export.IsEnabled) return;
        _busy = true; _form.IsEnabled = false; UpdateAvailability();
        try
        {
            var preset = CapturePreset();
            var path = await _pickDestination(preset.Name);
            if (path is null || _closed) return;
            var progress = new Progress<string>(file => { if (!_closed && _busy) Status("正在打包：" + file); });
            var mode = preset.EmbedResources ? ModpackExportMode.EmbedResourceFiles : ModpackExportMode.ModrinthReferences;
            var consent = _rights.IsChecked == true;
            await Task.Run(() => _catalog.ExportModpackAsync(_instance, preset.Files, preset.Name, preset.PackVersion, path, mode,
                consent, _options, progress, _token), _token);
            if (!_closed) Close();
        }
        catch (OperationCanceledException) when (_closed) { }
        catch (Exception error) { if (!_closed) Status(error.Message, true); }
        finally { _busy = false; if (!_closed) { _form.IsEnabled = true; UpdateAvailability(); } }
    }

    private void Status(string text, bool error = false)
    {
        _status.Text = text; _status.Foreground = error ? Palette.Error : Palette.Muted;
    }
}
