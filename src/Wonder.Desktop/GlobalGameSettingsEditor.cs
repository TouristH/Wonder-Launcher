// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;
using Wonder.Application;
using Wonder.Core;

namespace Wonder.Desktop;

internal sealed class GlobalGameSettingsEditor : UserControl, IDisposable
{
    internal void ShowMemorySettings()
    {
        _memorySliders["max"].BringIntoView();
        _memorySliders["max"].Focus();
    }

    private readonly InstanceService _service;
    private readonly TextBox _username = new() { MaxLength = 16 };
    private readonly StatusTextBlock _usernameStatus = new();
    private readonly Button _saveUsername = new() { Content = "保存离线用户名" };
    private string _loadedUsername = "";
    private bool _usernameDirty;
    private readonly Dictionary<string, TextBox> _fields = [];
    private readonly StackPanel _form = new() { Spacing = 16 };
    private readonly ComboBox _fullscreen = new() { ItemsSource = new[] { "继承实例原配置", "窗口模式", "全屏模式" }, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 200 };
    private readonly Dictionary<string, Slider> _memorySliders = [];
    private bool _balanced;
    private readonly CheckBox _clearJvm = new() { Content = "清空额外 JVM 参数" };
    private readonly CheckBox _clearGame = new() { Content = "清空额外游戏参数" };
    private readonly ToggleSwitch _versionIsolation = new() { OnContent = "开启", OffContent = "关闭" };
    private readonly ToggleSwitch _verifyBeforeLaunch = new() { OnContent = "开启", OffContent = "关闭" };
    private readonly StatusTextBlock _status = new();
    private readonly Button _retry = new() { Content = "重试读取实例设置", HorizontalAlignment = HorizontalAlignment.Left };
    private readonly StackPanel _actions = new() { Orientation = Orientation.Horizontal, Spacing = 10 };
    public Control Footer { get; }
    private bool _updating = true, _dirty, _disposed, _saving;
    private InstanceSettings _loaded = new();
    private bool _loadedIsolation = true;
    private bool _loadedVerifyBeforeLaunch = true;

    public GlobalGameSettingsEditor(InstanceService service)
    {
        _service = service;
        var body = new StackPanel { Spacing = 16 };
        body.Children.Add(PageStyles.Card(PageStyles.Hint("留空表示继承导入的原配置或内置默认值。全局设置覆盖原配置，实例的独立设置优先于全局设置。游戏目录由各实例单独管理。")));
        body.Children.Add(_form);
        var identity = PageStyles.FormSection("离线玩家名预设", "此名字作为账户管理中新增离线账户的预填值。实际启动使用账户管理所选账户；修改预设不会更换当前身份。");
        AutomationProperties.SetName(_username, "离线用户名");
        AutomationProperties.SetName(_saveUsername, "保存离线用户名");
        AutomationProperties.SetName(_usernameStatus, "离线用户名保存状态");
        _username.PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty && !_updating) { _usernameDirty = true; _usernameStatus.Text = "用户名尚未保存"; } };
        _saveUsername.Click += (_, _) => UiOperation.Start(() => ApplyAsync(() => _service.SetOfflineUsernameAsync(_username.Text ?? ""), error =>
        {
            _usernameStatus.IsError = error is not null;
            if (error is not null) _usernameStatus.Text = error;
            else { _loadedUsername = _service.Catalog.OfflineUsername; _usernameDirty = false; _usernameStatus.Text = "离线用户名已保存"; }
        }), () => _disposed);
        identity.Children.Add(_username); identity.Children.Add(_saveUsername); identity.Children.Add(_usernameStatus);
        _form.Children.Add(PageStyles.Card(identity));
        var isolation = PageStyles.FormSection("版本隔离", "为新安装的普通游戏实例分别保存存档、模组和配置。关闭后，新实例共用安装时所选的游戏目录。整合包使用自己的游戏目录。");
        AutomationProperties.SetName(_versionIsolation, "新实例版本隔离");
        _versionIsolation.IsCheckedChanged += (_, _) => MarkDirty();
        isolation.Children.Add(_versionIsolation);
        _form.Children.Add(PageStyles.Card(isolation));
        var integrity = PageStyles.FormSection("启动前校验游戏完整性", "每次启动游戏时先检查所需文件。若发现缺失或损坏，Wonder 会列出问题，询问是否修复并继续启动。此开关对全部实例生效。");
        AutomationProperties.SetName(_verifyBeforeLaunch, "启动前校验游戏完整性");
        _verifyBeforeLaunch.IsCheckedChanged += (_, _) => MarkDirty();
        integrity.Children.Add(_verifyBeforeLaunch);
        _form.Children.Add(PageStyles.Card(integrity));
        var java = PageStyles.FormSection("Java 与内存", "Java 留空时沿用实例配置；未配置时自动查找。内存单位为 MiB。");
        java.Children.Add(Field("java", "全局 Java 路径", "继承实例原配置 / 自动查找"));
        java.Children.Add(MemoryRow("min", "全局最小内存", "继承 / 默认 512", 512));
        java.Children.Add(MemoryRow("max", "全局最大内存", "继承 / 默认 4096", 4096));
        LinkMemory();
        _form.Children.Add(PageStyles.Card(java));
        var window = PageStyles.FormSection("游戏窗口", "分辨率与全屏模式应用于下次启动。");
        window.Children.Add(Pair(Field("width", "全局窗口宽度", "继承 / 默认 854"), Field("height", "全局窗口高度", "继承 / 默认 480")));
        AutomationProperties.SetName(_fullscreen, "全局窗口模式");
        _fullscreen.SelectionChanged += (_, _) => MarkDirty();
        window.Children.Add(PageStyles.Field("窗口模式", _fullscreen));
        _form.Children.Add(PageStyles.Card(window));
        var arguments = PageStyles.FormSection("额外启动参数", "留空继续继承；勾选清空可明确移除继承的额外参数。");
        arguments.Children.Add(Field("jvm", "全局额外 JVM 参数", "例如 -XX:+UseG1GC"));
        AutomationProperties.SetName(_clearJvm, "清空全局额外 JVM 参数");
        _clearJvm.IsCheckedChanged += (_, _) => { _fields["jvm"].IsEnabled = _clearJvm.IsChecked != true; MarkDirty(); };
        arguments.Children.Add(_clearJvm);
        arguments.Children.Add(Field("game", "全局额外游戏参数", "例如 --server localhost"));
        AutomationProperties.SetName(_clearGame, "清空全局额外游戏参数");
        _clearGame.IsCheckedChanged += (_, _) => { _fields["game"].IsEnabled = _clearGame.IsChecked != true; MarkDirty(); };
        arguments.Children.Add(_clearGame);
        _form.Children.Add(PageStyles.Card(arguments));
        var save = new Button { Content = "保存全局设置" };
        AutomationProperties.SetName(save, "保存全局设置");
        save.Click += (_, _) => UiOperation.Start(SaveAsync, () => _disposed);
        var reset = new Button { Content = "恢复继承设置" };
        AutomationProperties.SetName(reset, "恢复全局继承设置");
        reset.Click += (_, _) => UiOperation.Start(() => ApplyAsync(() => _service.UpdateGlobalSettingsAsync(new(), true, true), error =>
        {
            if (error is not null) Report(error, true);
            else { LoadValues(); Report("已恢复继承 · 实例的独立设置保持不变", false); }
        }), () => _disposed);
        // Saving is the primary action; restoring inheritance is destructive and stays quiet on the left.
        save.Background = Palette.Accent; save.Foreground = Palette.OnAccent; save.MinHeight = 36; save.Padding = new Thickness(18, 8);
        reset.Background = Brushes.Transparent; reset.BorderThickness = new Thickness(0); reset.Foreground = Palette.Muted; reset.Margin = new Thickness(0, 0, 20, 0);
        ToolTip.SetTip(reset, "恢复全局启动参数的继承设置，并开启新实例版本隔离和启动前完整性校验。");
        _actions.HorizontalAlignment = HorizontalAlignment.Right;
        _actions.Children.Add(reset); _actions.Children.Add(save);
        _status.Name = "GlobalSettingsStatus";
        AutomationProperties.SetName(_retry, "重试全局设置读取");
        _retry.Click += (_, _) => UiOperation.Start(_service.ReloadAsync, () => _disposed);
        var footer = new StackPanel { Spacing = 10, Margin = new Thickness(26, 14, 26, 18) };
        footer.Children.Add(_status); footer.Children.Add(_retry); footer.Children.Add(_actions);
        Footer = new Border { Background = Palette.Header, BorderBrush = Palette.Line, BorderThickness = new Thickness(0, 1, 0, 0), Child = footer };
        Content = body;
        LoadValues();
        service.Changed += ServiceChanged;
        RefreshAvailability();
    }

    private async Task SaveAsync()
    {
        try
        {
            var settings = new InstanceSettings
            {
                JavaPath = Optional("java"), MinimumMemoryMb = Number("min"), MaximumMemoryMb = Number("max"),
                WindowWidth = Number("width"), WindowHeight = Number("height"),
                FullScreen = _fullscreen.SelectedIndex == 0 ? null : _fullscreen.SelectedIndex == 2,
                JvmArguments = _clearJvm.IsChecked == true ? "" : Optional("jvm"),
                GameArguments = _clearGame.IsChecked == true ? "" : Optional("game")
            };
            settings.Validate();
            await ApplyAsync(() => _service.UpdateGlobalSettingsAsync(settings, _versionIsolation.IsChecked == true, _verifyBeforeLaunch.IsChecked == true), error =>
            {
                if (error is not null) Report(error, true);
                else { LoadValues(); Report("已保存 · 下次启动游戏时生效", false); }
            });
        }
        catch (ArgumentException ex) { Report(ex.Message, true); }
    }

    private async Task ApplyAsync(Func<Task<string?>> save, Action<string?> showResult)
    {
        if (_saving) return;
        _saving = true;
        RefreshAvailability();
        try
        {
            var error = await save();
            if (!_disposed) showResult(error);
        }
        finally
        {
            _saving = false;
            RefreshAvailability();
        }
    }

    private void LoadValues()
    {
        _updating = true;
        var catalog = _service.Catalog;
        _loaded = catalog.GlobalSettings;
        _loadedIsolation = catalog.VersionIsolationEnabled;
        _loadedVerifyBeforeLaunch = catalog.VerifyGameFilesBeforeLaunch;
        _versionIsolation.IsChecked = _loadedIsolation;
        _verifyBeforeLaunch.IsChecked = _loadedVerifyBeforeLaunch;
        if (!_usernameDirty) { _loadedUsername = catalog.OfflineUsername; _username.Text = _loadedUsername; }
        _fields["java"].Text = _loaded.JavaPath ?? "";
        _fields["min"].Text = _loaded.MinimumMemoryMb?.ToString() ?? "";
        _fields["max"].Text = _loaded.MaximumMemoryMb?.ToString() ?? "";
        _fields["width"].Text = _loaded.WindowWidth?.ToString() ?? "";
        _fields["height"].Text = _loaded.WindowHeight?.ToString() ?? "";
        _fields["jvm"].Text = _loaded.JvmArguments ?? "";
        _fields["game"].Text = _loaded.GameArguments ?? "";
        _fullscreen.SelectedIndex = _loaded.FullScreen is null ? 0 : _loaded.FullScreen == true ? 2 : 1;
        _clearJvm.IsChecked = _loaded.JvmArguments == "";
        _clearGame.IsChecked = _loaded.GameArguments == "";
        _dirty = false; _updating = false;
        RebalanceMemory();
        Report("已载入 · 编辑后点击保存全局设置", false);
    }

    private void ServiceChanged(object? sender, EventArgs args)
    {
        if (Dispatcher.UIThread.CheckAccess()) RefreshAvailability();
        else Dispatcher.UIThread.Post(RefreshAvailability);
    }

    private void RefreshAvailability()
    {
        if (_disposed) return;
        var wasBlocked = !_form.IsEnabled;
        _form.IsEnabled = !_service.IsReadBlocked && !_service.IsLoading && !_saving;
        _actions.IsEnabled = _form.IsEnabled;
        _saveUsername.IsEnabled = _form.IsEnabled;
        var catalog = _service.Catalog;
        if (!_usernameDirty && _loadedUsername != catalog.OfflineUsername)
        {
            var updating = _updating; _updating = true;
            _loadedUsername = catalog.OfflineUsername; _username.Text = _loadedUsername; _updating = updating;
        }
        _retry.IsVisible = _service.IsReadBlocked;
        if (_service.IsReadBlocked) Report(_service.Error ?? "实例设置读取失败。原文件已保留。", true);
        else if (!_dirty && !_saving && (wasBlocked || _loaded != catalog.GlobalSettings ||
            _loadedIsolation != catalog.VersionIsolationEnabled || _loadedVerifyBeforeLaunch != catalog.VerifyGameFilesBeforeLaunch)) LoadValues();
    }

    private void MarkDirty() { if (!_updating) { _dirty = true; Report("尚未保存 · 点击保存后应用于下次启动", false); } }
    private void Report(string message, bool error) { _status.Text = message; _status.IsError = error; }
    private string? Optional(string key) => string.IsNullOrWhiteSpace(_fields[key].Text) ? null : _fields[key].Text!.Trim();
    private int? Number(string key) => Optional(key) is not { } value ? null : int.TryParse(value, out var number) ? number : throw new ArgumentException("内存和窗口尺寸必须填写整数，或留空继承。");
    private Control Field(string key, string label, string placeholder)
    {
        var box = new TextBox { PlaceholderText = placeholder, MaxLength = 32768, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(box, label);
        box.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) MarkDirty(); };
        _fields.Add(key, box);
        return PageStyles.Field(label.Replace("全局", ""), box);
    }
    /// <summary>
    /// A memory field: the number box stays for exact values and for inheritance (empty = inherit),
    /// with a slider underneath for the common case. Dragging writes into the box, so both paths
    /// produce the same saved value and everything that reads the box keeps working.
    /// </summary>
    private Control MemoryRow(string key, string label, string placeholder, int inherited)
    {
        var field = Field(key, label, placeholder);
        // Value starts at a real number: left at the default 0, the first layout pass coerces it up
        // to Minimum and Avalonia reports that as a value change the handler would write into the box.
        var slider = new Slider
        {
            Minimum = 512, Maximum = 32768, Value = inherited, SmallChange = 512, LargeChange = 1024, TickFrequency = 512,
            IsSnapToTickEnabled = true, MinHeight = 30, Margin = new Thickness(0, 2, 0, 0),
        };
        AutomationProperties.SetName(slider, label + "滑块");
        AutomationProperties.SetHelpText(slider, "拖动调整，或在上方直接输入精确值；留空表示继承。");
        var syncing = false;
        slider.PropertyChanged += (_, e) =>
        {
            // A range change coerces Value too; that is not the user choosing a number, and writing
            // it back would turn an inherited (empty) field into a concrete value.
            if (e.Property != RangeBase.ValueProperty || syncing || _balanced) return;
            syncing = true;
            try
            {
                var box1 = _fields[key];
                var rounded = (int)Math.Round(slider.Value / 512) * 512;
                if (box1.Text != rounded.ToString()) box1.Text = rounded.ToString();
            }
            finally { syncing = false; }
        };
        ((StackPanel)field).Children.Add(slider);
        _memorySliders[key] = slider;
        return field;
    }

    /// <summary>
    /// Minimum and maximum memory taken together: the floor cannot pass the ceiling. The range is
    /// what moves, never the text — the box stays the single source of truth (and the place an
    /// inherited or exact value is written). Rebalancing updates both ranges and positions;
    /// <c>Validate()</c> has the last word on save.
    /// </summary>
    private void LinkMemory()
    {
        _fields["min"].PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) RebalanceMemory(); };
        _fields["max"].PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) RebalanceMemory(); };
        foreach (var slider in _memorySliders.Values)
            slider.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty) RebalanceMemory(); };
        RebalanceMemory();
    }

    private void RebalanceMemory()
    {
        if (_balanced) return;
        _balanced = true;
        try
        {
            var min = _memorySliders["min"];
            var max = _memorySliders["max"];
            var hasMin = int.TryParse(_fields["min"].Text, out var minimum);
            var hasMax = int.TryParse(_fields["max"].Text, out var maximum);
            if (!hasMin) minimum = InstanceSettings.Defaults.MinimumMemoryMb!.Value;
            if (!hasMax) maximum = InstanceSettings.Defaults.MaximumMemoryMb!.Value;
            min.Maximum = Math.Clamp(maximum, 512, 32768);
            max.Minimum = Math.Clamp(minimum, 512, 32768);
            // Keep text as the source of truth even when the previous range clipped a value.
            min.Value = Math.Clamp(minimum, min.Minimum, min.Maximum);
            max.Value = Math.Clamp(maximum, max.Minimum, max.Maximum);
            min.Opacity = hasMin ? 1 : .6; max.Opacity = hasMax ? 1 : .6;
        }
        finally { _balanced = false; }
    }

    private static Grid Pair(Control left, Control right)
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,14,*") };
        grid.Children.Add(left); Grid.SetColumn(right, 2); grid.Children.Add(right); return grid;
    }
    public void Dispose() { _disposed = true; _service.Changed -= ServiceChanged; }
}
