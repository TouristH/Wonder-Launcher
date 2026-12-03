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
    private readonly TextBlock _rootHeading = PageStyles.Hint(), _empty = PageStyles.Hint(), _detailTitle = PageStyles.Hint(), _detailVersion = PageStyles.Hint();
    private readonly InstanceIconView _detailIcon = new(48);
    private readonly InstanceLaunchSettingsEditor _settingsEditor;
    private readonly Dictionary<string, InstanceLaunchSettingsEditor.Draft> _drafts = new();
    private readonly TextBlock _status = PageStyles.Hint(), _error = PageStyles.Error();
    private readonly Button _import, _refreshRoot, _refresh, _retry, _repair, _backups, _fromBackup;
    private bool _closed, _showDetails, _closeWithOwner, _preparingDelete;
    private int _pendingRefresh;
    private string? _currentId, _rootPath, _localError;

    public InstanceManagerWindow(InstanceService service, Func<Task<string?>>? pickDirectory = null, InstanceLayout initialLayout = InstanceLayout.Grid,
        Action<InstanceLayout>? layoutChanged = null, Action<string, InstanceContentKind>? browseResources = null, DownloadService? downloadService = null)
    {
        _service = service; _pickDirectory = pickDirectory; _layoutChanged = layoutChanged;
        _contentPage = new InstanceContentPage(service, this, browseResources) { Margin = new Thickness(0, 12, 0, 0) };
        Title = "实例管理 · Wonder Launcher"; Width = 1050; Height = 820; MinWidth = 800; MinHeight = 580;
        WindowStartupLocation = WindowStartupLocation.CenterOwner; PageStyles.ApplyWindowTheme(this);
        WonderMark.ApplyIcon(this);
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(24) };
        var heading = new StackPanel { Spacing = 6, Margin = new Thickness(0, 0, 0, 20) };
        heading.Children.Add(new TextBlock { Text = "实例管理", FontSize = 28, FontWeight = FontWeight.SemiBold, Foreground = Palette.Text });
        heading.Children.Add(PageStyles.Hint("点击实例选择启动目标；通过卡片右侧按钮打开设置或删除。")); layout.Children.Add(heading);
        var body = new Grid();
        _browser.ColumnDefinitions = new ColumnDefinitions("280,22,*");
        var sidebar = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        var rootHeader = new StackPanel { Spacing = 12 };
        rootHeader.Children.Add(new TextBlock { Text = "游戏目录", FontSize = 17, Foreground = Palette.Text });
        _import = Button("选择实例目录", "添加游戏目录…", async () => await Import()); rootHeader.Children.Add(_import); sidebar.Children.Add(rootHeader);
        _fromBackup = Button("从备份还原实例", "从备份还原…", () => InstanceBackupWindow.ShowAsync(this, _service, null));
        rootHeader.Children.Add(_fromBackup);
        if (downloadService is not null)
            rootHeader.Children.Add(Button("导入本地整合包", "导入本地整合包…", () => ModpackArchiveWindow.ImportAsync(this, service, downloadService)));
        AutomationProperties.SetName(_roots, "游戏根目录列表");
        var rootScroll = new ScrollViewer { Content = _roots, Margin = new Thickness(0, 12, 0, 12), HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetRow(rootScroll, 1); sidebar.Children.Add(rootScroll);
        var rootActions = new StackPanel { Spacing = 10 };
        _refreshRoot = Button("刷新游戏目录", "重新扫描此目录", async () =>
        {
            if (_rootPath is not { } path) return;
            _localError = null; await _service.ReadGameDirectoryAsync(path); _localError = _service.Error; Refresh();
        });
        rootActions.Children.Add(_refreshRoot);
        rootActions.Children.Add(PageStyles.Hint("可添加 .minecraft、versions 或单个实例目录，也支持 Prism / MultiMC。"));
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
        var childHint = PageStyles.Hint("高亮实例是启动游戏组件的当前目标。"); childHint.Margin = new Thickness(0, 6, 0, 12); Grid.SetRow(childHint, 1); children.Children.Add(childHint);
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
            _showDetails = false; Refresh(); ReadDetailDirectory();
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
        _repair = Button("检查并修复实例", "检查并修复", async () =>
        {
            if (_service.Catalog.Instances.FirstOrDefault(item => item.Id == _currentId) is { } instance)
                await InstanceRepairWindow.ShowAsync(this, _service, instance);
        });
        sideActions.Children.Add(_repair);
        _backups = Button("实例克隆与备份", "克隆与备份", async () =>
        {
            if (_service.Catalog.Instances.FirstOrDefault(item => item.Id == _currentId) is { } item)
                await InstanceBackupWindow.ShowAsync(this, _service, item);
        });
        sideActions.Children.Add(_backups);
        Grid.SetColumn(sideActions, 3); detailHeader.Children.Add(sideActions); _detailPage.Children.Add(detailHeader);
        _settingsEditor = new InstanceLaunchSettingsEditor(service, _drafts) { Margin = new Thickness(0, 12, 0, 0) };
        _detailTabs.Items.Add(new TabItem { Header = "启动设置", Content = _settingsEditor });
        _detailTabs.Items.Add(new TabItem { Header = "资源管理", Content = _contentPage });
        if (downloadService?.Catalog is Wonder.Infrastructure.MinecraftDownloadCatalog catalog)
        {
            var pack = PageStyles.FormSection("整合包", "可分享此实例，或为本地导入的整合包选择新版归档，核对文件变更后更新。");
            pack.Children.Add(Button("从本地整合包更新", "从本地整合包更新…", async () =>
            {
                if (service.Catalog.Instances.FirstOrDefault(item => item.Id == _currentId) is { } instance)
                    await ModpackArchiveWindow.ImportAsync(this, service, downloadService, instance);
            }));
            pack.Children.Add(Button("导出整合包", "导出整合包…", async () =>
            {
                if (service.Catalog.Instances.FirstOrDefault(item => item.Id == _currentId) is { } instance)
                    await ModpackArchiveWindow.ExportAsync(this, catalog, downloadService.Options, instance);
            }));
            _detailTabs.Items.Add(new TabItem { Header = "整合包", Content = pack });
        }
        _detailTabs.SelectedIndex = 0;
        Grid.SetRow(_detailTabs, 1); _detailPage.Children.Add(_detailTabs);
        body.Children.Add(_detailPage); Grid.SetRow(body, 1); layout.Children.Add(body);
        var footer = new StackPanel { Spacing = 8, Margin = new Thickness(0, 16, 0, 0) };
        _error.MaxHeight = 70; footer.Children.Add(_error); footer.Children.Add(_status);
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
        var roots = catalog.GameDirectories.Select(path => new RootRow(path, catalog.Instances.Count(x => SameRoot(x.GameDirectoryGroup, path)))).ToArray();
        _rootPath = _service.SelectedGameDirectory ?? roots.FirstOrDefault()?.Path;
        if (!_rootRows.SequenceEqual(roots))
        {
            _rootRows = roots; _roots.Children.Clear();
            foreach (var root in roots)
            {
                var card = new InstanceBrowserCard("游戏目录：" + root.Name, root.Name, root.Count + " 个实例", root.Path,
                    () => _service.SelectGameDirectory(root.Path), () => UiOperation.Start(() => EditDirectory(root.Path), () => _closed),
                    () => UiOperation.Start(() => DeleteDirectory(root.Path), () => _closed),
                    () => UiOperation.Start(() => ConfirmUntrackAsync(root.Name, root.Path, null), () => _closed));
                card.Tag = root.Path; _roots.Children.Add(card);
            }
        }
        foreach (var card in _roots.Children.OfType<InstanceBrowserCard>()) card.Selected = SameRoot((string)card.Tag!, _rootPath);
        var rows = catalog.Instances.Where(x => SameRoot(x.GameDirectoryGroup, _rootPath))
            .Select(x => new InstanceRow(x.Id, x.Name, x.VersionLabel, InstanceLaunchSettingsEditor.SourceName(x.Source), x.SourcePath, x.PresetIconPath)).ToArray();
        if (!_instanceRows.SequenceEqual(rows))
        {
            _instanceRows = rows; _list.Children.Clear();
            foreach (var row in rows)
            {
                var card = new InstanceBrowserCard("实例：" + row.Name, row.Name, row.Version, row.Source + " · " + row.Path,
                    () => UiOperation.Start(() => SelectInstanceAsync(row.Id), () => _closed), () => OpenInstance(row.Id),
                    () => UiOperation.Start(() => DeleteInstance(row.Id), () => _closed),
                    () => UiOperation.Start(() => ConfirmUntrackAsync(row.Name, row.Path, row.Id), () => _closed),
                    catalog.Instances.Single(x => x.Id == row.Id));
                card.Tag = row.Id; _list.Children.Add(card);
            }
            SizeInstanceCards();
        }
        foreach (var card in _list.Children.OfType<InstanceBrowserCard>()) card.Selected = (string?)card.Tag == selected?.Id;
        foreach (var card in _list.Children.Concat(_roots.Children).OfType<InstanceBrowserCard>())
        {
            card.SettingsButton.IsEnabled = !_service.IsBusy && !_service.IsReadBlocked;
            card.DeleteButton.IsEnabled = !_service.IsBusy && !_service.IsReadBlocked;
            card.UntrackButton.IsEnabled = card.DeleteButton.IsEnabled;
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
        if (_showDetails && instance is not null) _settingsEditor.Refresh(instance);
        _error.Text = _service.IsReadBlocked ? _service.Error : _localError ?? "";
        _error.IsVisible = !string.IsNullOrEmpty(_error.Text); ToolTip.SetTip(_error, _error.Text);
        _retry.IsVisible = _service.IsReadBlocked;
        _status.Text = selected is null ? "尚未选择启动实例。" : "当前启动实例：" + selected.Name; ToolTip.SetTip(_status, _status.Text);
        _import.IsEnabled = !_service.IsBusy; _refresh.IsEnabled = instance is not null && !_service.IsBusy;
        _refreshRoot.IsEnabled = _rootPath is not null && !_service.IsBusy;
        _repair.IsEnabled = instance is not null && _service.CanRepair && !_service.IsBusy && !_service.IsReadBlocked;
        _backups.IsEnabled = instance is not null && _service.CanManageBackups && !_service.IsBusy && !_service.IsReadBlocked;
        _fromBackup.IsVisible = catalog.Instances.Count == 0 && _service.CanManageBackups;
        _fromBackup.IsEnabled = !_service.IsBusy && !_service.IsReadBlocked;
    }
    private void ReadDetailDirectory()
    {
        if (_currentId is not { } id) return;
        var instance = _service.Catalog.Instances.FirstOrDefault(x => x.Id == id);
        if (instance is not null) UiOperation.Start(() => _service.ReadGameDirectoryAsync(instance.GameDirectoryGroup), () => _closed);
    }
    private static Button Button(string name, string label, Action action) =>
        PageStyles.Button(label, name, action, margin: new Thickness(0));
    private Button Button(string name, string label, Func<Task> action) =>
        Button(name, label, () => UiOperation.Start(action, () => _closed));
    private static string CanonicalRoot(string path) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
    private static bool SameRoot(string path, string? other) => other is not null && string.Equals(CanonicalRoot(path), CanonicalRoot(other), WonderPath.Comparison);
    private void OpenInstance(string id)
    {
        var instance = _service.Catalog.Instances.FirstOrDefault(x => x.Id == id);
        if (instance is null) return;
        _localError = null; _currentId = id;
        _detailTabs.SelectedIndex = 0;
        _settingsEditor.ShowInstance(instance); _showDetails = true;
        Refresh();
    }

    internal void ShowInstanceList()
    {
        _showDetails = false; Refresh(); ReadDetailDirectory();
    }

    internal void ShowMemorySettings(string id)
    {
        OpenInstance(id);
        UpdateLayout();
        _settingsEditor.FocusMemory();
    }

    private async Task SelectInstanceAsync(string id)
    {
        _localError = null; _localError = await _service.SelectAsync(id); Refresh();
    }
    private Task DeleteInstance(string id) => ConfirmDelete(() => _service.PrepareDeleteInstance(id));
    private async Task ConfirmUntrackAsync(string name, string path, string? instanceId)
    {
        var label = instanceId is null ? "停止跟踪目录" : "取消实例登记";
        var dialog = new Window { Title = label, Width = 500, SizeToContent = SizeToContent.Height,
            FontFamily = FontFamily, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        WonderMark.ApplyIcon(dialog);
        PageStyles.ApplyWindowTheme(dialog);
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
        actions.Children.Add(Button("保留登记", "保留登记", () => dialog.Close(false)));
        actions.Children.Add(Button("确认" + label, label, () => dialog.Close(true)));
        dialog.Content = new StackPanel { Margin = new Thickness(24), Spacing = 12, Children =
        {
            PageStyles.DialogTitle(label + " · " + name), PageStyles.Body(path, selectable: true),
            PageStyles.Hint(instanceId is null
                ? "Wonder 将移除这个目录及其下属实例的登记。磁盘上的文件会保留。以后可通过「添加游戏目录」重新登记。"
                : "Wonder 将从列表移除这个实例。磁盘上的文件会保留，重新扫描会跳过它。以后可通过「添加游戏目录」手动重新导入。"), actions
        } };
        if (!await dialog.ShowDialog<bool>(this)) return;
        _localError = instanceId is null ? await _service.StopTrackingDirectoryAsync(path) : await _service.UntrackInstanceAsync(instanceId);
        foreach (var id in _drafts.Keys.Where(id => !_service.Catalog.Instances.Any(x => x.Id == id)).ToArray()) _drafts.Remove(id);
        Refresh();
    }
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
    private sealed record RootRow(string Path, int Count)
    {
        public string Name => System.IO.Path.GetFileName(Path) is { Length: > 0 } name ? name : Path;
    }
    private sealed record InstanceRow(string Id, string Name, string Version, string Source, string Path, string? PresetIconPath);
}
