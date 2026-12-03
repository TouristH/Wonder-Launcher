// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.Application;
using Wonder.Core;

namespace Wonder.Desktop;

internal sealed class InstanceLaunchSettingsEditor : Grid
{
    internal sealed record Draft(GameInstance Baseline, Dictionary<string, string> Text, int Fullscreen, bool ClearJvm, bool ClearGame);
    private readonly InstanceService _service;
    private readonly WrapPanel _conflictActions = new() { ItemSpacing = 6 };
    private GameInstance? _baseline;
    private bool _updating, _saving;
    private string? _error;
    private readonly Dictionary<string, TextBox> _fields = new();
    private readonly Dictionary<string, Draft> _drafts;
    private readonly Dictionary<string, Slider> _memorySliders = new();
    private bool _balanced;
    private int _inheritedMinimumMemory = 512, _inheritedMaximumMemory = 4096;
    private readonly ComboBox _fullscreen = new() { ItemsSource = new[] { "继承来源", "窗口", "全屏" }, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _clearJvm = new() { Content = "清空来源的额外 JVM 参数" }, _clearGame = new() { Content = "清空来源的额外游戏参数" };
    private readonly TextBlock _details = PageStyles.Hint(), _effective = PageStyles.Hint();
    private readonly StatusTextBlock _draftStatus = new();
    private readonly StackPanel _editor = new() { Spacing = 13 };
    private readonly WrapPanel _saveActions = new();

    public InstanceLaunchSettingsEditor(InstanceService service, Dictionary<string, Draft> drafts)
    {
        _service = service;
        _drafts = drafts;
        var form = new StackPanel { Spacing = 14 };
        _details.TextWrapping = TextWrapping.Wrap; form.Children.Add(PageStyles.Card(_details)); form.Children.Add(_editor);
        var basic = SettingSection("实例信息", "自定义名称只保存在 Wonder，实例路径保持原样。");
        AddField(basic, "name", "实例名称");
        AddField(basic, "directory", "游戏目录", "继承来源游戏目录");
        _editor.Children.Add(PageStyles.Card(basic));
        var runtime = SettingSection("Java 与内存", "留空使用全局偏好或来源配置，单实例设置优先。");
        AddField(runtime, "java", "Java 路径", "继承全局或来源；未指定时自动查找 Java");
        AddSliderField(runtime, "min", "最小内存 MiB");
        AddSliderField(runtime, "max", "最大内存 MiB");
        LinkMemory();
        _editor.Children.Add(PageStyles.Card(runtime));
        var display = SettingSection("游戏窗口", "为此实例指定窗口尺寸和显示模式。");
        var dimensions = Pair(); AddField(dimensions.Left, "width", "窗口宽度"); AddField(dimensions.Right, "height", "窗口高度"); display.Children.Add(dimensions.Grid);
        var fullscreen = new StackPanel { Spacing = 5 }; fullscreen.Children.Add(PageStyles.Hint("窗口模式")); fullscreen.Children.Add(_fullscreen); display.Children.Add(fullscreen);
        _editor.Children.Add(PageStyles.Card(display));
        AutomationProperties.SetName(_fullscreen, "窗口模式");
        var advanced = SettingSection("高级启动参数", "留空继承全局或来源，勾选清空可显式禁用额外参数。");
        AddField(advanced, "jvm", "额外 JVM 参数", "留空继承；含空格的值请加双引号"); advanced.Children.Add(_clearJvm);
        AddField(advanced, "game", "额外游戏参数", "留空继承；身份、目录和窗口使用上方设置项"); advanced.Children.Add(_clearGame);
        _editor.Children.Add(PageStyles.Card(advanced));
        _clearJvm.IsCheckedChanged += (_, _) => { _fields["jvm"].IsEnabled = _clearJvm.IsChecked != true; MarkDraft(); };
        _clearGame.IsCheckedChanged += (_, _) => { _fields["game"].IsEnabled = _clearGame.IsChecked != true; MarkDraft(); };
        _fullscreen.SelectionChanged += (_, _) => MarkDraft();
        _editor.Children.Add(PageStyles.Hint("数值和路径留空表示继承。保存后用于下次启动，不改写来源启动器的配置。"));
        var saveInstance = PageStyles.Button("保存设置", "保存实例设置", () => UiOperation.Start(() => SaveAsync(false)));
        saveInstance.Background = Palette.Accent; saveInstance.Foreground = Palette.OnAccent; saveInstance.MinHeight = 36; saveInstance.Padding = new Thickness(18, 8);
        var resetInstance = PageStyles.Button("清除实例覆盖", "恢复来源设置", () => UiOperation.Start(() => SaveAsync(true)));
        resetInstance.Background = Brushes.Transparent; resetInstance.BorderThickness = new Thickness(0); resetInstance.Foreground = Palette.Muted;
        resetInstance.Margin = new Thickness(0, 0, 20, 0);
        ToolTip.SetTip(resetInstance, "清除此实例的全部覆盖设置，回到来源配置。");
        _saveActions.ItemSpacing = 10; _saveActions.HorizontalAlignment = HorizontalAlignment.Right;
        _saveActions.Children.Add(resetInstance); _saveActions.Children.Add(saveInstance);
        var saveFooter = new StackPanel { Spacing = 6, Margin = new Thickness(0, 10, 0, 0) };
        saveFooter.Children.Add(_saveActions); saveFooter.Children.Add(_draftStatus);
        _conflictActions.Children.Add(PageStyles.Button("载入已保存值", "放弃草稿并载入已保存值", Reload));
        _conflictActions.Children.Add(PageStyles.Button("保留我的修改", "合并当前实例设置和我的草稿", MergeDraft));
        saveFooter.Children.Add(_conflictActions);
        form.Children.Add(new Expander { Header = "当前有效设置与来源诊断", Content = _effective, HorizontalAlignment = HorizontalAlignment.Stretch });
        var scroll = new ScrollViewer { Content = form, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        RowDefinitions = new RowDefinitions("*,Auto");
        Children.Add(scroll);
        SetRow(saveFooter, 1);
        Children.Add(saveFooter);
    }

    public void ShowInstance(GameInstance instance)
    {
        _error = null;
        LoadFields(instance);
        Refresh(instance);
    }

    public void Refresh(GameInstance instance)
    {
        if (_baseline?.Id != instance.Id) return;
        if (!WonderPath.Comparer.Equals(_baseline.GameDirectoryGroup, instance.GameDirectoryGroup))
            LoadFields(instance);
        bool dirty = _drafts.ContainsKey(instance.Id);
        bool conflict = _baseline.Name != instance.Name || _baseline.Overrides != instance.Overrides;
        if (!dirty && conflict) { LoadFields(instance); conflict = false; }
        _details.Text = SourceName(instance.Source) + "  ·  " + instance.SourcePath;
        var s = instance.EffectiveSettings;
        var warnings = instance.NativeConfigurationDiagnostic is { } diagnostic ? instance.Warnings.Prepend(diagnostic) : instance.Warnings;
        _effective.Text = $"Java：{s.JavaPath ?? "自动查找"}\n内存：{s.MinimumMemoryMb}–{s.MaximumMemoryMb} MiB\n窗口：{s.WindowWidth} × {s.WindowHeight} · {(s.FullScreen == true ? "全屏" : "窗口")}\n游戏目录：{s.GameDirectory}\n配置来源：{instance.ConfigSource}\n\n" + string.Join("\n", warnings);
        var inherited = (instance with { Overrides = new() }).EffectiveSettings;
        _inheritedMinimumMemory = inherited.MinimumMemoryMb!.Value;
        _inheritedMaximumMemory = inherited.MaximumMemoryMb!.Value;
        RebalanceMemory();
        _fields["min"].PlaceholderText = "继承 · " + inherited.MinimumMemoryMb; _fields["max"].PlaceholderText = "继承 · " + inherited.MaximumMemoryMb;
        _fields["width"].PlaceholderText = "继承 · " + inherited.WindowWidth; _fields["height"].PlaceholderText = "继承 · " + inherited.WindowHeight;

        _editor.IsEnabled = !_saving && !_service.IsReadBlocked;
        _saveActions.IsEnabled = _editor.IsEnabled && !conflict;
        _saveActions.IsVisible = !conflict;
        _conflictActions.IsVisible = conflict;
        _conflictActions.IsEnabled = !_saving;
        _draftStatus.Text = conflict ? "其他入口已保存设置。选「保留我的修改」可合并草稿；两处都修改的字段采用你的值，核对后再保存。"
            : _error ?? (dirty ? "未保存的编辑 · 切换实例时保留" : "设置已保存 · 空白项继承全局或来源");
        _draftStatus.IsError = conflict || _error is not null;
    }

    private void Reload()
    {
        if (_baseline is not { } baseline || _service.Catalog.Instances.FirstOrDefault(x => x.Id == baseline.Id) is not { } latest) return;
        _drafts.Remove(baseline.Id);
        ShowInstance(latest);
    }

    private static Draft FromSaved(GameInstance instance)
    {
        var settings = instance.Overrides;
        var text = new Dictionary<string, string>
        {
            ["name"] = instance.Name, ["java"] = settings.JavaPath ?? "", ["directory"] = settings.GameDirectory ?? "",
            ["min"] = settings.MinimumMemoryMb?.ToString() ?? "", ["max"] = settings.MaximumMemoryMb?.ToString() ?? "",
            ["width"] = settings.WindowWidth?.ToString() ?? "", ["height"] = settings.WindowHeight?.ToString() ?? "",
            ["jvm"] = settings.JvmArguments ?? "", ["game"] = settings.GameArguments ?? ""
        };
        return new Draft(instance, text, settings.FullScreen switch { true => 2, false => 1, null => 0 },
            settings.JvmArguments == "", settings.GameArguments == "");
    }

    private void MergeDraft()
    {
        if (_baseline is not { } baseline || !_drafts.TryGetValue(baseline.Id, out var local) ||
            _service.Catalog.Instances.FirstOrDefault(x => x.Id == baseline.Id) is not { } current) return;
        var original = FromSaved(baseline);
        var latest = FromSaved(current);
        foreach (var field in local.Text)
            if (field.Value != original.Text[field.Key]) latest.Text[field.Key] = field.Value;
        // The clear flag and free text encode one argument override; merge them together.
        bool jvmEdited = original.ClearJvm != local.ClearJvm || original.Text["jvm"] != local.Text["jvm"];
        bool gameEdited = original.ClearGame != local.ClearGame || original.Text["game"] != local.Text["game"];
        if (jvmEdited) latest.Text["jvm"] = local.Text["jvm"];
        if (gameEdited) latest.Text["game"] = local.Text["game"];
        _drafts[baseline.Id] = latest with
        {
            ClearJvm = jvmEdited ? local.ClearJvm : latest.ClearJvm,
            ClearGame = gameEdited ? local.ClearGame : latest.ClearGame,
            Fullscreen = local.Fullscreen != original.Fullscreen ? local.Fullscreen : latest.Fullscreen
        };
        ShowInstance(current);
    }

    private void LoadFields(GameInstance instance)
    {
        var wasUpdating = _updating; _updating = true;
        try
        {
            var inherited = (instance with { Overrides = new() }).EffectiveSettings;
            _inheritedMinimumMemory = inherited.MinimumMemoryMb!.Value;
            _inheritedMaximumMemory = inherited.MaximumMemoryMb!.Value;
            var draft = _drafts.GetValueOrDefault(instance.Id) ?? FromSaved(instance);
            var oldRoot = draft.Baseline.GameDirectoryGroup;
            var newRoot = instance.GameDirectoryGroup;
            if (!WonderPath.Comparer.Equals(oldRoot, newRoot))
            {
                // A shortcut can be unmounted for the entire move. Rebase its draft when next displayed.
                var editable = new InstanceSettings { JavaPath = draft.Text["java"], GameDirectory = draft.Text["directory"],
                    JvmArguments = draft.Text["jvm"], GameArguments = draft.Text["game"] };
                var moved = InstanceService.RebaseSettings(editable, oldRoot, newRoot);
                draft.Text["java"] = moved.JavaPath ?? "";
                draft.Text["directory"] = moved.GameDirectory ?? "";
                draft.Text["jvm"] = moved.JvmArguments ?? "";
                draft.Text["game"] = moved.GameArguments ?? "";
                var baseline = draft.Baseline with { RootDirectory = instance.RootDirectory, CollectionDirectory = instance.CollectionDirectory,
                    Overrides = InstanceService.RebaseSettings(draft.Baseline.Overrides, oldRoot, newRoot) };
                _drafts[instance.Id] = draft = draft with { Baseline = baseline };
            }
            _baseline = draft.Baseline;
            foreach (var field in _fields) field.Value.Text = draft.Text[field.Key];
            RebalanceMemory();
            _fullscreen.SelectedIndex = draft.Fullscreen; _clearJvm.IsChecked = draft.ClearJvm; _clearGame.IsChecked = draft.ClearGame;
        }
        finally { _updating = wasUpdating; }
    }

    private void MarkDraft()
    {
        if (_updating || _baseline is not { } baseline) return;
        _drafts[baseline.Id] = new Draft(baseline, _fields.ToDictionary(x => x.Key, x => x.Value.Text ?? ""),
            _fullscreen.SelectedIndex, _clearJvm.IsChecked == true, _clearGame.IsChecked == true);
        _error = null;
        if (!_conflictActions.IsVisible)
        {
            _draftStatus.Text = "未保存的编辑 · 点击保存后用于下次启动";
            _draftStatus.IsError = false;
        }
    }

    private async Task SaveAsync(bool reset)
    {
        if (_saving || _baseline is not { } baseline) return;
        var draft = _drafts.GetValueOrDefault(baseline.Id);
        _saving = true;
        _error = null;
        _editor.IsEnabled = _saveActions.IsEnabled = false;
        try
        {
            string? Value(string key) => string.IsNullOrWhiteSpace(_fields[key].Text) ? null : _fields[key].Text!.Trim();
            int? Number(string key) => Value(key) is not { } text ? null : int.TryParse(text, out var value) ? value : throw new ArgumentException("内存和窗口尺寸必须是整数。");
            var settings = reset ? new InstanceSettings() : new InstanceSettings
            {
                JavaPath = Value("java"), GameDirectory = Value("directory"), MinimumMemoryMb = Number("min"), MaximumMemoryMb = Number("max"), WindowWidth = Number("width"), WindowHeight = Number("height"),
                FullScreen = _fullscreen.SelectedIndex == 0 ? null : _fullscreen.SelectedIndex == 2,
                JvmArguments = _clearJvm.IsChecked == true ? "" : Value("jvm"), GameArguments = _clearGame.IsChecked == true ? "" : Value("game")
            };
            var name = reset ? baseline.Name : Value("name") ?? "";
            _error = await _service.UpdateInstanceAsync(baseline, name, settings);
            if (_error is null)
            {
                if (ReferenceEquals(_drafts.GetValueOrDefault(baseline.Id), draft)) _drafts.Remove(baseline.Id);
                if (_baseline?.Id == baseline.Id && _service.Catalog.Instances.FirstOrDefault(x => x.Id == baseline.Id) is { } updated)
                    LoadFields(updated);
                if (!reset && baseline.Overrides.GameDirectory != settings.GameDirectory)
                    await _service.ReadGameDirectoryAsync(baseline.GameDirectoryGroup);
            }
        }
        catch (ArgumentException ex) { _error = ex.Message; }
        finally
        {
            _saving = false;
            if (_service.Catalog.Instances.FirstOrDefault(x => x.Id == _baseline?.Id) is { } current) Refresh(current);
        }
    }

    public void FocusMemory()
    {
        _memorySliders["max"].BringIntoView();
        _memorySliders["max"].Focus();
    }

    private void AddField(StackPanel parent, string key, string label, string? placeholder = null)
    {
        var panel = new StackPanel { Spacing = 5 }; panel.Children.Add(PageStyles.Hint(label));
        var input = new TextBox { PlaceholderText = placeholder, MaxLength = key == "name" ? 120 : 32768, HorizontalAlignment = HorizontalAlignment.Stretch };
        AutomationProperties.SetName(input, label); input.PropertyChanged += (_, args) => { if (args.Property == TextBox.TextProperty) MarkDraft(); };
        _fields[key] = input; panel.Children.Add(input); parent.Children.Add(panel);
    }
    /// <summary>A field plus a slider for the common case; the box keeps exact values and inheritance.</summary>
    private void AddSliderField(StackPanel parent, string key, string label)
    {
        AddField(parent, key, label);
        var panel = (StackPanel)parent.Children[^1];
        var box = _fields[key];
        // Value starts at the floor: left at the default 0, the first layout pass coerces it up to
        // Minimum and Avalonia reports that as a value change the handler would write into the box.
        var slider = new Slider
        {
            Minimum = 512, Maximum = 32768, Value = 512, SmallChange = 512, LargeChange = 1024, TickFrequency = 512,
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
                var rounded = (int)Math.Round(slider.Value / 512) * 512;
                if (box.Text != rounded.ToString()) box.Text = rounded.ToString();
            }
            finally { syncing = false; }
        };
        panel.Children.Add(slider);
        _memorySliders[key] = slider;
    }

    /// <summary>The floor and the ceiling move each other's range; the text stays the source of truth.</summary>
    private void LinkMemory()
    {
        foreach (var key in new[] { "min", "max" })
            _fields[key].PropertyChanged += (_, e) => { if (e.Property == TextBox.TextProperty) RebalanceMemory(); };
        foreach (var slider in _memorySliders.Values)
            slider.PropertyChanged += (_, e) => { if (e.Property == RangeBase.ValueProperty) RebalanceMemory(); };
        RebalanceMemory();
    }

    private void RebalanceMemory()
    {
        if (_balanced || !_memorySliders.TryGetValue("min", out var min) || !_memorySliders.TryGetValue("max", out var max)) return;
        _balanced = true;
        try
        {
            var hasMin = int.TryParse(_fields["min"].Text, out var minimum);
            var hasMax = int.TryParse(_fields["max"].Text, out var maximum);
            if (!hasMin) minimum = _inheritedMinimumMemory;
            if (!hasMax) maximum = _inheritedMaximumMemory;
            min.Maximum = Math.Clamp(maximum, 512, 32768);
            max.Minimum = Math.Clamp(minimum, 512, 32768);
            // Update both ranges before their values; range coercion must never overwrite a draft.
            min.Value = Math.Clamp(minimum, min.Minimum, min.Maximum);
            max.Value = Math.Clamp(maximum, max.Minimum, max.Maximum);
            min.Opacity = hasMin ? 1 : .6; max.Opacity = hasMax ? 1 : .6;
        }
        finally { _balanced = false; }
    }

    private static (Grid Grid, StackPanel Left, StackPanel Right) Pair()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,16,*"), RowDefinitions = new RowDefinitions("Auto,Auto") };
        var left = new StackPanel();
        var right = new StackPanel();
        grid.Children.Add(left);
        SetColumn(right, 2);
        grid.Children.Add(right);
        grid.SizeChanged += (_, args) =>
        {
            bool stacked = args.NewSize.Width < 300;
            SetColumnSpan(left, stacked ? 3 : 1);
            SetColumn(right, stacked ? 0 : 2);
            SetColumnSpan(right, stacked ? 3 : 1);
            SetRow(right, stacked ? 1 : 0);
        };
        return (grid, left, right);
    }
    private static StackPanel SettingSection(string title, string description) =>
        PageStyles.FormSection(title, description, accentTitle: true);
    internal static string SourceName(InstanceSource source) => source switch { InstanceSource.Wonder => "Wonder", InstanceSource.Hmcl => "HMCL", InstanceSource.Pcl => "PCL", InstanceSource.Prism => "Prism", InstanceSource.MultiMc => "MultiMC", _ => "官方目录" };

}
