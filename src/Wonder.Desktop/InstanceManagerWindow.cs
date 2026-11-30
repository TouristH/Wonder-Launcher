// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Wonder.Application;
using Wonder.Core;
using Wonder.Workspace;

namespace Wonder.Desktop;

internal sealed class InstanceManagerWindow : ToolWindow
{
    private readonly InstanceService _service;
    private readonly Func<Task<string?>>? _pickDirectory;
    private readonly StackPanel _roots = new() { Spacing = 12 };
    private readonly WrapPanel _list = new();
    private readonly ScrollViewer _instanceScroll;
    private readonly ToggleButton _listView = new() { Content = "列表", MinHeight = 34 }, _gridView = new() { Content = "网格", MinHeight = 34 };
    private readonly Action<InstanceLayout>? _layoutChanged;
    private InstanceLayout _layout;
    private RootRow[] _rootRows = [];
    private InstanceRow[] _instanceRows = [];
    private readonly Grid _browser = new(), _detailPage = new();
    private readonly TabControl _detailTabs = new();
    private readonly InstanceContentPage _contentPage;
    private readonly TextBlock _rootHeading = Text(), _empty = Text(), _detailTitle = Text(), _detailVersion = Text();
    private readonly InstanceIconView _detailIcon = new(48);
    private readonly Dictionary<string, TextBox> _fields = new();
    private readonly Dictionary<string, Draft> _drafts = new();
    private readonly Dictionary<string, Slider> _memorySliders = new();
    private bool _balanced;
    private int _inheritedMinimumMemory = 512, _inheritedMaximumMemory = 4096;
    private readonly ComboBox _fullscreen = new() { ItemsSource = new[] { "继承来源", "窗口", "全屏" }, SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly CheckBox _clearJvm = new() { Content = "清空来源的额外 JVM 参数" }, _clearGame = new() { Content = "清空来源的额外游戏参数" };
    private readonly TextBlock _details = Text(), _effective = Text(), _status = Text(), _error = Text(), _draftStatus = Text();
    private readonly StackPanel _editor = new() { Spacing = 13 };
    private readonly StackPanel _saveActions = new() { Orientation = Orientation.Horizontal, Spacing = 10 };
    private readonly Button _import, _refreshRoot, _refresh, _retry;
    private bool _updating, _closed, _showDetails, _savingSettings, _closeWithOwner, _preparingDelete;
    private int _pendingRefresh;
    private string? _currentId, _rootPath, _localError;

    public InstanceManagerWindow(InstanceService service, Func<Task<string?>>? pickDirectory = null, InstanceLayout initialLayout = InstanceLayout.Grid,
        Action<InstanceLayout>? layoutChanged = null, Action<string, InstanceContentKind>? browseResources = null)
    {
        _service = service; _pickDirectory = pickDirectory; _layoutChanged = layoutChanged;
        _contentPage = new InstanceContentPage(service, this, browseResources) { Margin = new Thickness(0, 12, 0, 0) };
        Title = "实例管理 · Wonder Launcher"; Width = 1050; Height = 820; MinWidth = 800; MinHeight = 580;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; Background = Palette.Background; Foreground = Palette.Text;
        WonderMark.ApplyIcon(this);
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(24) };
        var heading = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 20) };
        heading.Children.Add(new TextBlock { Text = "实例管理", FontSize = 28, FontWeight = FontWeight.SemiBold, Foreground = Palette.Text });
        heading.Children.Add(Text("点击实例选择启动目标；通过卡片右侧按钮打开设置或删除。")); layout.Children.Add(heading);
        var body = new Grid();
        _browser.ColumnDefinitions = new ColumnDefinitions("280,22,*");
        var sidebar = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        var rootHeader = new StackPanel { Spacing = 12 };
        rootHeader.Children.Add(new TextBlock { Text = "游戏目录", FontSize = 17, Foreground = Palette.Text });
        _import = Button("选择实例目录", "添加游戏目录…", async () => await Import()); rootHeader.Children.Add(_import); sidebar.Children.Add(rootHeader);
        AutomationProperties.SetName(_roots, "游戏根目录列表");
        var rootScroll = new ScrollViewer { Content = _roots, Margin = new Thickness(0, 12, 0, 12), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(rootScroll, 1); sidebar.Children.Add(rootScroll);
        var rootActions = new StackPanel { Spacing = 10 };
        _refreshRoot = Button("刷新游戏目录", "重新扫描此目录", async () =>
        {
            if (_rootPath is not { } path) return;
            _localError = null; await _service.ImportAsync(path); _localError = _service.Error; Refresh();
        });
        rootActions.Children.Add(_refreshRoot);
        rootActions.Children.Add(Text("可添加 .minecraft、versions 或单个实例目录，也支持 Prism / MultiMC。"));
        Grid.SetRow(rootActions, 2); sidebar.Children.Add(rootActions); _browser.Children.Add(sidebar);
        var children = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*") };
        var instanceHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        _rootHeading.FontSize = 17; _rootHeading.Foreground = Palette.Text; _rootHeading.VerticalAlignment = VerticalAlignment.Center;
        _rootHeading.TextWrapping = TextWrapping.NoWrap; _rootHeading.TextTrimming = TextTrimming.CharacterEllipsis;
        _rootHeading.Margin = new Thickness(0, 0, 12, 0); instanceHeader.Children.Add(_rootHeading);
        var viewModes = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 4 };
        AutomationProperties.SetName(_listView, "实例列表视图"); AutomationProperties.SetName(_gridView, "实例网格视图");
        ToolTip.SetTip(_listView, "长条卡片，纵向排列"); ToolTip.SetTip(_gridView, "紧凑卡片，网格排列");
        _listView.Click += (_, _) => ChangeLayout(InstanceLayout.List); _gridView.Click += (_, _) => ChangeLayout(InstanceLayout.Grid);
        viewModes.Children.Add(_listView); viewModes.Children.Add(_gridView); Grid.SetColumn(viewModes, 1); instanceHeader.Children.Add(viewModes);
        children.Children.Add(instanceHeader);
        var childHint = Text("高亮实例是启动游戏组件的当前目标。"); childHint.Margin = new Thickness(0, 6, 0, 12); Grid.SetRow(childHint, 1); children.Children.Add(childHint);
        AutomationProperties.SetName(_list, "目录中的实例");
        _list.SizeChanged += (_, _) => SizeInstanceCards();
        _instanceScroll = new ScrollViewer { Content = _list, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(_instanceScroll, 2); children.Children.Add(_instanceScroll);
        _empty.Margin = new Thickness(16); Grid.SetRow(_empty, 2); children.Children.Add(_empty);
        Grid.SetColumn(children, 2); _browser.Children.Add(children); body.Children.Add(_browser);

        _detailPage.RowDefinitions = new RowDefinitions("Auto,*");
        var detailHeader = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,18,*,Auto"), Margin = new Thickness(0, 0, 0, 16) };
        detailHeader.Children.Add(Button("返回游戏目录", "← 游戏目录", () =>
        {
            RememberDraft(); _showDetails = false; Refresh(); ReadDetailDirectory();
        }));
        var identity = new StackPanel { Spacing = 4 };
        _detailTitle.FontSize = 20; _detailTitle.Foreground = Palette.Text; _detailTitle.FontWeight = FontWeight.SemiBold;
        _detailTitle.TextTrimming = TextTrimming.CharacterEllipsis; _detailTitle.TextWrapping = TextWrapping.NoWrap;
        _detailVersion.Foreground = Palette.Accent;
        identity.Children.Add(_detailTitle); identity.Children.Add(_detailVersion);
        var detailIdentity = new Grid { ColumnDefinitions = new ColumnDefinitions("48,12,*") };
        detailIdentity.Children.Add(_detailIcon); Grid.SetColumn(identity, 2); detailIdentity.Children.Add(identity);
        Grid.SetColumn(detailIdentity, 2); detailHeader.Children.Add(detailIdentity);
        var sideActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        _refresh = Button("刷新实例来源", "重新读取来源", async () => { if (_currentId is { } id) { _localError = null; await _service.RefreshAsync(id); _localError = _service.Error; Refresh(); } });
        sideActions.Children.Add(_refresh);
        Grid.SetColumn(sideActions, 3); detailHeader.Children.Add(sideActions); _detailPage.Children.Add(detailHeader);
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
        var fullscreen = new StackPanel { Spacing = 5 }; fullscreen.Children.Add(Text("窗口模式")); fullscreen.Children.Add(_fullscreen); display.Children.Add(fullscreen);
        _editor.Children.Add(PageStyles.Card(display));
        AutomationProperties.SetName(_fullscreen, "窗口模式");
        var advanced = SettingSection("高级启动参数", "留空继承全局或来源，勾选清空可显式禁用额外参数。");
        AddField(advanced, "jvm", "额外 JVM 参数", "留空继承；含空格的值请加双引号"); advanced.Children.Add(_clearJvm);
        AddField(advanced, "game", "额外游戏参数", "留空继承；身份、目录和窗口使用上方设置项"); advanced.Children.Add(_clearGame);
        _editor.Children.Add(PageStyles.Card(advanced));
        _clearJvm.IsCheckedChanged += (_, _) => { _fields["jvm"].IsEnabled = _clearJvm.IsChecked != true; MarkDraft(); };
        _clearGame.IsCheckedChanged += (_, _) => { _fields["game"].IsEnabled = _clearGame.IsChecked != true; MarkDraft(); };
        _fullscreen.SelectionChanged += (_, _) => MarkDraft();
        _editor.Children.Add(Text("数值和路径留空表示继承。保存后用于下次启动，不改写来源启动器的配置。"));
        var saveInstance = Button("保存实例设置", "保存设置", async () => await SaveAsync());
        saveInstance.Background = Palette.Accent; saveInstance.Foreground = Palette.OnAccent; saveInstance.MinHeight = 36; saveInstance.Padding = new Thickness(18, 8);
        var resetInstance = Button("恢复来源设置", "清除实例覆盖", async () =>
        {
            if (_currentId is { } id) await SaveSettingsAsync(id, () => _service.UpdateSettingsAsync(id, new()));
        });
        resetInstance.Background = Brushes.Transparent; resetInstance.BorderThickness = new Thickness(0); resetInstance.Foreground = Palette.Muted;
        resetInstance.Margin = new Thickness(0, 0, 20, 0);
        ToolTip.SetTip(resetInstance, "清除此实例的全部覆盖设置，回到来源配置。");
        _saveActions.Spacing = 10; _saveActions.HorizontalAlignment = HorizontalAlignment.Right;
        _saveActions.Children.Add(resetInstance); _saveActions.Children.Add(saveInstance);
        var saveFooter = new StackPanel { Spacing = 6, Margin = new Thickness(0, 10, 0, 0) };
        saveFooter.Children.Add(_saveActions); saveFooter.Children.Add(_draftStatus);
        form.Children.Add(new Expander { Header = "当前有效设置与来源诊断", Content = _effective, HorizontalAlignment = HorizontalAlignment.Stretch });
        var scroll = new ScrollViewer { Content = form, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, VerticalScrollBarVisibility = ScrollBarVisibility.Auto };
        var settingsPage = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), Margin = new Thickness(0, 12, 0, 0) };
        settingsPage.Children.Add(scroll);
        Grid.SetRow(saveFooter, 1); settingsPage.Children.Add(saveFooter);
        _detailTabs.Items.Add(new TabItem { Header = "启动设置", Content = settingsPage });
        _detailTabs.Items.Add(new TabItem { Header = "资源管理", Content = _contentPage });
        _detailTabs.SelectedIndex = 0;
        Grid.SetRow(_detailTabs, 1); _detailPage.Children.Add(_detailTabs);
        body.Children.Add(_detailPage); Grid.SetRow(body, 1); layout.Children.Add(body);
        var footer = new StackPanel { Spacing = 8, Margin = new Thickness(0, 16, 0, 0) };
        _error.Foreground = Palette.Error; _error.MaxHeight = 70; footer.Children.Add(_error); footer.Children.Add(_status);
        _retry = Button("重试实例索引读取", "重试读取实例索引", async () => { _localError = null; await _service.ReloadAsync(); });
        footer.Children.Add(_retry);
        Grid.SetRow(footer, 2); layout.Children.Add(footer); Content = layout;
        _detailTabs.SelectionChanged += (_, args) =>
        {
            if (ReferenceEquals(args.Source, _detailTabs)) Refresh();
        };
        _service.Changed += Changed;
        Closing += (_, args) => _closeWithOwner = args.CloseReason is WindowCloseReason.OwnerWindowClosing or WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown;
        Closed += (_, _) =>
        {
            _closed = true; _service.Changed -= Changed;
            _contentPage.Dispose();
            if (_showDetails && !_closeWithOwner) ReadDetailDirectory();
        };
        SetLayout(initialLayout); Refresh();
    }

    private async Task Import()
    {
        try
        {
            _localError = null;
            var path = _pickDirectory is not null ? await _pickDirectory() : (await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = "选择已有游戏或实例目录", AllowMultiple = false })).FirstOrDefault()?.TryGetLocalPath();
            if (path is not null)
            {
                await _service.ImportAsync(path);
                _localError = _service.Error;
                var fullPath = CanonicalRoot(path);
                var imported = _service.Catalog.Instances.FirstOrDefault(x =>
                    SameRoot(x.GameDirectoryGroup, fullPath) || SameRoot(x.SourcePath, fullPath) || SameRoot(x.DefaultGameDirectory, fullPath) ||
                    x.SourcePath.StartsWith(fullPath + Path.DirectorySeparatorChar, WonderPath.Comparison));
                if (imported is not null)
                {
                    _service.SelectGameDirectory(imported.GameDirectoryGroup);
                    if (!SameRoot(imported.GameDirectoryGroup, fullPath)) await _service.ReadGameDirectoryAsync(imported.GameDirectoryGroup);
                }
            }
        }
        catch (Exception ex) { _localError = "目录选择失败：" + ex.Message; }
        Refresh();
    }
    private void Changed(object? sender, EventArgs args)
    {
        if (Dispatcher.UIThread.CheckAccess()) Refresh();
        else if (Interlocked.Exchange(ref _pendingRefresh, 1) == 0) Dispatcher.UIThread.Post(() => { Interlocked.Exchange(ref _pendingRefresh, 0); Refresh(); });
    }
    private void Refresh()
    {
        if (_closed) return;
        var catalog = _service.Catalog;
        var selected = catalog.Instances.FirstOrDefault(x => x.Id == catalog.SelectedInstanceId);
        var instance = catalog.Instances.FirstOrDefault(x => x.Id == _currentId);
        _updating = true;
        try
        {
            var roots = catalog.GameDirectories.Select(path => new RootRow(path, catalog.Instances.Count(x => SameRoot(x.GameDirectoryGroup, path)))).ToArray();
            _rootPath = _service.SelectedGameDirectory ?? roots.FirstOrDefault()?.Path;
            if (!_rootRows.SequenceEqual(roots))
            {
                _rootRows = roots; _roots.Children.Clear();
                foreach (var root in roots)
                {
                    var card = new InstanceBrowserCard("游戏目录：" + root.Name, root.Name, root.Count + " 个实例", root.Path,
                        () => _service.SelectGameDirectory(root.Path), () => UiOperation.Start(() => EditDirectory(root.Path), () => _closed),
                        () => UiOperation.Start(() => DeleteDirectory(root.Path), () => _closed));
                    card.Tag = root.Path; _roots.Children.Add(card);
                }
            }
            foreach (var card in _roots.Children.OfType<InstanceBrowserCard>()) card.Selected = SameRoot((string)card.Tag!, _rootPath);
            var rows = catalog.Instances.Where(x => SameRoot(x.GameDirectoryGroup, _rootPath))
                .Select(x => new InstanceRow(x.Id, x.Name, x.VersionLabel, SourceName(x.Source), x.SourcePath, x.PresetIconPath)).ToArray();
            if (!_instanceRows.SequenceEqual(rows))
            {
                _instanceRows = rows; _list.Children.Clear();
                foreach (var row in rows)
                {
                    var card = new InstanceBrowserCard("实例：" + row.Name, row.Name, row.Version, row.Source + " · " + row.Path,
                        () => UiOperation.Start(() => SelectInstanceAsync(row.Id), () => _closed), () => OpenInstance(row.Id),
                        () => UiOperation.Start(() => DeleteInstance(row.Id), () => _closed), catalog.Instances.Single(x => x.Id == row.Id));
                    card.Tag = row.Id; _list.Children.Add(card);
                }
                SizeInstanceCards();
            }
            foreach (var card in _list.Children.OfType<InstanceBrowserCard>()) card.Selected = (string?)card.Tag == selected?.Id;
            foreach (var card in _list.Children.Concat(_roots.Children).OfType<InstanceBrowserCard>())
            {
                card.SettingsButton.IsEnabled = !_service.IsBusy && !_service.IsReadBlocked;
                card.DeleteButton.IsEnabled = !_service.IsBusy && !_service.IsReadBlocked;
                card.SelectButton.IsEnabled = !_service.IsReadBlocked;
            }
            _rootHeading.Text = roots.FirstOrDefault(x => SameRoot(x.Path, _rootPath)) is { } selectedRoot ? selectedRoot.Name + " · " + rows.Length + " 个实例" : "已有实例";
            ToolTip.SetTip(_rootHeading, _rootPath);
            _empty.Text = roots.Length == 0 ? "还没有添加游戏目录\n\n点击左侧“添加游戏目录”，读取已经安装的 Minecraft。" : "此目录暂无实例\n\n安装游戏后可重新扫描，也可以通过目录卡片设置或删除这个目录。";
            _empty.IsVisible = rows.Length == 0;
            if (instance is null) { _showDetails = false; _currentId = null; }
            _browser.IsVisible = !_showDetails; _detailPage.IsVisible = _showDetails;
            _contentPage.SetInstance(_showDetails && _detailTabs.SelectedIndex == 1 ? instance : null);
            _detailTitle.Text = instance?.Name; ToolTip.SetTip(_detailTitle, instance?.Name);
            _detailVersion.Text = instance?.VersionLabel;
            _detailIcon.IsVisible = instance is not null;
            if (instance is not null) _detailIcon.SetInstance(instance);
            _details.Text = instance is null ? "" : SourceName(instance.Source) + "  ·  " + instance.SourcePath;
            if (instance is not null)
            {
                var s = instance.EffectiveSettings;
                var warnings = instance.NativeConfigurationDiagnostic is { } diagnostic ? instance.Warnings.Prepend(diagnostic) : instance.Warnings;
                _effective.Text = $"Java：{s.JavaPath ?? "自动查找"}\n内存：{s.MinimumMemoryMb}–{s.MaximumMemoryMb} MiB\n窗口：{s.WindowWidth} × {s.WindowHeight} · {(s.FullScreen == true ? "全屏" : "窗口")}\n游戏目录：{s.GameDirectory}\n配置来源：{instance.ConfigSource}\n\n" + string.Join("\n", warnings);
                var inherited = (instance with { Overrides = new() }).EffectiveSettings;
                _inheritedMinimumMemory = inherited.MinimumMemoryMb!.Value;
                _inheritedMaximumMemory = inherited.MaximumMemoryMb!.Value;
                RebalanceMemory();
                _fields["min"].PlaceholderText = "继承 · " + inherited.MinimumMemoryMb; _fields["max"].PlaceholderText = "继承 · " + inherited.MaximumMemoryMb;
                _fields["width"].PlaceholderText = "继承 · " + inherited.WindowWidth; _fields["height"].PlaceholderText = "继承 · " + inherited.WindowHeight;
            }
            _error.Text = _service.IsReadBlocked ? _service.Error : _localError ?? "";
            _error.IsVisible = !string.IsNullOrEmpty(_error.Text); ToolTip.SetTip(_error, _error.Text);
            _retry.IsVisible = _service.IsReadBlocked;
            _status.Text = selected is null ? "尚未选择启动实例。" : "当前启动实例：" + selected.Name; ToolTip.SetTip(_status, _status.Text);
            _import.IsEnabled = !_service.IsBusy; _refresh.IsEnabled = instance is not null && !_service.IsBusy;
            _refreshRoot.IsEnabled = _rootPath is not null && !_service.IsBusy;
            _editor.IsEnabled = _saveActions.IsEnabled = !_savingSettings && !_service.IsReadBlocked;
        }
        finally { _updating = false; }
    }
    private void LoadFields(GameInstance instance)
    {
        var wasUpdating = _updating; _updating = true;
        try
        {
            var inherited = (instance with { Overrides = new() }).EffectiveSettings;
            _inheritedMinimumMemory = inherited.MinimumMemoryMb!.Value;
            _inheritedMaximumMemory = inherited.MaximumMemoryMb!.Value;
            if (!_drafts.TryGetValue(instance.Id, out var draft))
            {
                var s = instance.Overrides;
                draft = new(new() { ["name"] = instance.Name, ["java"] = s.JavaPath ?? "", ["directory"] = s.GameDirectory ?? "", ["min"] = s.MinimumMemoryMb?.ToString() ?? "", ["max"] = s.MaximumMemoryMb?.ToString() ?? "", ["width"] = s.WindowWidth?.ToString() ?? "", ["height"] = s.WindowHeight?.ToString() ?? "", ["jvm"] = s.JvmArguments ?? "", ["game"] = s.GameArguments ?? "" }, s.FullScreen is null ? 0 : s.FullScreen == true ? 2 : 1, s.JvmArguments == "", s.GameArguments == "");
            }
            foreach (var field in _fields) field.Value.Text = draft.Text[field.Key];
            RebalanceMemory();
            _fullscreen.SelectedIndex = draft.Fullscreen; _clearJvm.IsChecked = draft.ClearJvm; _clearGame.IsChecked = draft.ClearGame;
            _draftStatus.Text = _drafts.ContainsKey(instance.Id) ? "未保存的编辑 · 切换实例时保留" : "设置已保存 · 空白项继承全局或来源";
        }
        finally { _updating = wasUpdating; }
    }
    private void RememberDraft()
    {
        if (_currentId is { } id && _draftStatus.Text?.StartsWith("未保存") == true)
            _drafts[id] = new(_fields.ToDictionary(x => x.Key, x => x.Value.Text ?? ""), _fullscreen.SelectedIndex, _clearJvm.IsChecked == true, _clearGame.IsChecked == true);
    }
    private void ReadDetailDirectory()
    {
        if (_currentId is not { } id) return;
        var instance = _service.Catalog.Instances.FirstOrDefault(x => x.Id == id);
        if (instance is not null) UiOperation.Start(() => _service.ReadGameDirectoryAsync(instance.GameDirectoryGroup), () => _closed);
    }
    private void MarkDraft() { if (!_updating) _draftStatus.Text = "未保存的编辑 · 点击保存后用于下次启动"; }
    private async Task SaveAsync()
    {
        if (_currentId is not { } id) return;
        try
        {
            string? Value(string key) => string.IsNullOrWhiteSpace(_fields[key].Text) ? null : _fields[key].Text!.Trim();
            int? Number(string key) => Value(key) is not { } text ? null : int.TryParse(text, out var value) ? value : throw new ArgumentException("内存和窗口尺寸必须是整数。");
            var settings = new InstanceSettings
            {
                JavaPath = Value("java"), GameDirectory = Value("directory"), MinimumMemoryMb = Number("min"), MaximumMemoryMb = Number("max"), WindowWidth = Number("width"), WindowHeight = Number("height"),
                FullScreen = _fullscreen.SelectedIndex == 0 ? null : _fullscreen.SelectedIndex == 2,
                JvmArguments = _clearJvm.IsChecked == true ? "" : Value("jvm"), GameArguments = _clearGame.IsChecked == true ? "" : Value("game")
            };
            var previous = _service.Catalog.Instances.FirstOrDefault(x => x.Id == id);
            var name = Value("name") ?? "";
            await SaveSettingsAsync(id, () => _service.UpdateInstanceAsync(id, name, settings), previous?.Overrides.GameDirectory != settings.GameDirectory);
        }
        catch (ArgumentException ex) { _localError = ex.Message; }
        Refresh();
    }

    private async Task SaveSettingsAsync(string id, Func<Task<string?>> save, bool refreshDirectory = false)
    {
        if (_savingSettings) return;
        _savingSettings = true;
        _localError = null;
        Refresh();
        try
        {
            _localError = await save();
            if (_closed || _localError is not null) return;
            _drafts.Remove(id);
            if (_currentId == id && _service.Catalog.Instances.FirstOrDefault(item => item.Id == id) is { } updated)
            {
                LoadFields(updated);
                if (refreshDirectory) ReadDetailDirectory();
            }
        }
        finally
        {
            _savingSettings = false;
            Refresh();
        }
    }
    private void AddField(StackPanel parent, string key, string label, string? placeholder = null)
    {
        var panel = new StackPanel { Spacing = 5 }; panel.Children.Add(Text(label));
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
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,16,*") }; var left = new StackPanel(); var right = new StackPanel();
        grid.Children.Add(left); Grid.SetColumn(right, 2); grid.Children.Add(right); return (grid, left, right);
    }
    private static Button Button(string name, string label, Action action)
    {
        var button = new Button { Content = label, MinHeight = 34 }; AutomationProperties.SetName(button, name); button.Click += (_, _) => action(); return button;
    }
    private Button Button(string name, string label, Func<Task> action) =>
        Button(name, label, () => UiOperation.Start(action, () => _closed));
    private static TextBlock Text(string text = "") => new() { Text = text, FontSize = 12, Foreground = Palette.Muted, TextWrapping = TextWrapping.Wrap };
    private static string SourceName(InstanceSource source) => source switch { InstanceSource.Wonder => "Wonder", InstanceSource.Hmcl => "HMCL", InstanceSource.Pcl => "PCL", InstanceSource.Prism => "Prism", InstanceSource.MultiMc => "MultiMC", _ => "官方目录" };
    private static string CanonicalRoot(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    private static bool SameRoot(string path, string? other) => other is not null && string.Equals(CanonicalRoot(path), CanonicalRoot(other), WonderPath.Comparison);
    private void OpenInstance(string id)
    {
        var instance = _service.Catalog.Instances.FirstOrDefault(x => x.Id == id);
        if (instance is null) return;
        RememberDraft(); _localError = null; _currentId = id;
        _detailTabs.SelectedIndex = 0;
        LoadFields(instance); _showDetails = true;
        Refresh();
    }

    internal void ShowInstanceList()
    {
        RememberDraft(); _showDetails = false; Refresh(); ReadDetailDirectory();
    }

    internal void ShowMemorySettings(string id)
    {
        OpenInstance(id);
        UpdateLayout();
        _memorySliders["max"].BringIntoView();
        _memorySliders["max"].Focus();
    }

    private async Task SelectInstanceAsync(string id)
    {
        _localError = null; _localError = await _service.SelectAsync(id); Refresh();
    }
    private Task DeleteInstance(string id) => ConfirmDelete(() => _service.PrepareDeleteInstance(id));
    private Task DeleteDirectory(string path) => ConfirmDelete(() => _service.PrepareDeleteDirectory(path));
    private async Task ConfirmDelete(Func<InstanceDeletePlan> prepare)
    {
        if (_preparingDelete) return;
        _preparingDelete = true;
        try
        {
            _localError = null;
            var plan = await Task.Run(prepare);
            if (_closed) return;
            var dialog = new DeleteConfirmationWindow(plan.Title, plan.Path, plan.Description, async word =>
            {
                var deleted = await _service.DeleteAsync(plan, word);
                return deleted ? null : _service.Error ?? "删除未完成。";
            }) { FontFamily = FontFamily };
            await dialog.ShowDialog<bool>(this);
            foreach (var id in _drafts.Keys.Where(id => !_service.Catalog.Instances.Any(x => x.Id == id)).ToArray()) _drafts.Remove(id);
        }
        catch (Exception ex) { _localError = ex.Message; }
        finally { _preparingDelete = false; Refresh(); }
    }
    private async Task EditDirectory(string path)
    {
        try
        {
            _localError = null;
            var dialog = new DirectorySettingsWindow(path, async target =>
            {
                var moved = await _service.MoveDirectoryAsync(path, target);
                if (!moved) return _service.Error ?? "目录修改未完成。";
                if (_closed) return null;
                _service.SelectGameDirectory(target);
                foreach (var draft in _drafts.Values)
                    foreach (var key in new[] { "java", "directory", "jvm", "game" })
                    {
                        var text = draft.Text[key];
                        if (string.Equals(text, path, WonderPath.Comparison)) draft.Text[key] = target;
                        else draft.Text[key] = text.Replace(path + Path.DirectorySeparatorChar, target + Path.DirectorySeparatorChar, WonderPath.Comparison);
                    }
                await _service.ReadGameDirectoryAsync(target);
                return null;
            }) { FontFamily = FontFamily };
            await dialog.ShowDialog<bool>(this);
        }
        catch (Exception ex) { _localError = ex.Message; }
        Refresh();
    }
    private void SizeInstanceCards()
    {
        var width = _list.Bounds.Width;
        if (width <= 0) return;
        var columns = Math.Max(1, (int)(width / 220));
        var gridWidth = Math.Min(260, Math.Max(1, width / columns - 10));
        foreach (var card in _list.Children.OfType<InstanceBrowserCard>())
        {
            var isList = _layout == InstanceLayout.List;
            card.Width = isList ? width : gridWidth;
            card.Margin = new Thickness(0, 0, isList ? 0 : 10, 10);
        }
    }
    public void SetLayout(InstanceLayout layout)
    {
        _layout = layout;
        _listView.IsChecked = layout == InstanceLayout.List; _gridView.IsChecked = layout == InstanceLayout.Grid;
        SizeInstanceCards();
    }
    private void ChangeLayout(InstanceLayout layout)
    {
        var changed = _layout != layout;
        SetLayout(layout);
        if (!changed) return;
        _instanceScroll.Offset = default;
        _layoutChanged?.Invoke(layout);
    }
    private static StackPanel SettingSection(string title, string description)
    {
        var panel = new StackPanel { Spacing = 12 };
        panel.Children.Add(new TextBlock { Text = title, Foreground = Palette.Accent, FontSize = 17, FontWeight = FontWeight.SemiBold });
        panel.Children.Add(PageStyles.Hint(description)); return panel;
    }
    private sealed record RootRow(string Path, int Count)
    {
        public string Name => System.IO.Path.GetFileName(Path) is { Length: > 0 } name ? name : Path;
    }
    private sealed record InstanceRow(string Id, string Name, string Version, string Source, string Path, string? PresetIconPath);
    private sealed record Draft(Dictionary<string, string> Text, int Fullscreen, bool ClearJvm, bool ClearGame);
}
