// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Wonder.Application;
using Wonder.Core;
using Wonder.Workspace;

namespace Wonder.Desktop.Components;

internal sealed class InstanceSelectionPanel : Grid
{
    private readonly ComponentPresentationContext _context;
    private readonly InstanceService _service;
    private readonly Grid _browser = new() { RowDefinitions = new RowDefinitions("32,Auto,*,Auto"), ColumnDefinitions = new ColumnDefinitions("0,*") };
    private readonly ListBox _directories = new();
    private readonly ComboBox _directoryPicker = new() { HorizontalAlignment = HorizontalAlignment.Stretch, PlaceholderText = "选择游戏目录" };
    private readonly ListBox _instances = new();
    private readonly Button _rescan;
    private readonly Button _resources;
    private readonly Button _settings;
    private readonly Button _repair;
    private static readonly ConditionalWeakTable<ComponentItem, Dictionary<string, InstanceLaunchSettingsEditor.Draft>> ShortcutDrafts = new();
    private Dictionary<string, InstanceLaunchSettingsEditor.Draft>? _drafts;
    private InstanceLaunchSettingsEditor? _settingsEditor;
    private readonly Action<string, InstanceContentKind>? _browseResources;
    private InstanceContentPage? _page;
    private Visual[] _owners = [];
    private string? _detailId;
    private readonly TextBlock _detailHeading = PageStyles.SectionTitle("");
    private readonly TextBlock _empty = PageStyles.Hint("");
    private readonly TextBlock _error = PageStyles.Error();
    private string[] _paths = [];
    private GameInstance[] _items = [];
    private bool _syncing;

    public InstanceSelectionPanel(ComponentPresentationContext context, InstanceService service, Action<string, InstanceContentKind>? browseResources)
    {
        _context = context;
        _service = service;
        Margin = new Thickness(10);
        _browseResources = browseResources;
        Children.Add(_browser);
        var heading = PageStyles.SectionTitle("实例管理");
        SetColumnSpan(heading, 2);
        _browser.Children.Add(heading);

        var directoryTemplate = new FuncDataTemplate<string>((path, _) =>
        {
            var name = Path.GetFileName(path);
            var label = new TextBlock { Text = string.IsNullOrEmpty(name) ? path : name, TextTrimming = TextTrimming.CharacterEllipsis };
            ToolTip.SetTip(label, path);
            AutomationProperties.SetName(label, path);
            return label;
        });
        _directories.ItemTemplate = _directoryPicker.ItemTemplate = directoryTemplate;
        AutomationProperties.SetName(_directories, "浏览游戏目录");
        AutomationProperties.SetName(_directoryPicker, "切换游戏目录");
        _directories.Margin = new Thickness(0, 0, 8, 0);
        _directoryPicker.Margin = new Thickness(0, 0, 0, 4);
        SetRow(_directoryPicker, 1);
        SetColumnSpan(_directoryPicker, 2);
        SetRow(_directories, 2);
        _browser.Children.Add(_directoryPicker);
        _browser.Children.Add(_directories);
        _directories.SelectionChanged += (_, _) => SelectDirectory(_directories.SelectedItem);
        _directoryPicker.SelectionChanged += (_, _) => SelectDirectory(_directoryPicker.SelectedItem);

        _instances.ItemTemplate = new FuncDataTemplate<GameInstance>((item, _) => GameComponents.InstanceChoice(item));
        AutomationProperties.SetName(_instances, "选择启动实例");
        _instances.SelectionChanged += (_, _) =>
        {
            if (!_syncing && _instances.SelectedItem is GameInstance item) _context.Invoke("select", item.Id);
        };
        SetRow(_instances, 2);
        SetColumn(_instances, 1);
        _browser.Children.Add(_instances);
        _empty.Margin = new Thickness(8);
        _empty.IsHitTestVisible = false;
        SetRow(_empty, 2);
        SetColumn(_empty, 1);
        _browser.Children.Add(_empty);

        var actions = new WrapPanel();
        _rescan = PageStyles.Button("重新扫描", "重新扫描当前游戏目录", () => context.Invoke("rescan-directory"));
        actions.Children.Add(_rescan);
        _settings = PageStyles.Button("启动设置", "编辑所选实例的启动设置", OpenSettings);
        actions.Children.Add(_settings);
        _resources = PageStyles.Button("资源管理", "管理所选实例的资源", OpenResources);
        actions.Children.Add(_resources);
        _repair = PageStyles.Button("检查并修复", "检查并修复所选实例", OpenRepair);
        actions.Children.Add(_repair);
        var manage = PageStyles.Button("管理窗口", "打开实例管理", () => context.Invoke("manage"));
        manage.IsEnabled = !context.IsPreview;
        actions.Children.Add(manage);
        _error.MaxLines = 2;
        _error.TextTrimming = TextTrimming.CharacterEllipsis;
        var footer = new StackPanel { Margin = new Thickness(0, 4, 0, 0), Children = { _error, actions } };
        SetRow(footer, 3);
        SetColumnSpan(footer, 2);
        _browser.Children.Add(footer);

        _directories.IsVisible = false;
        SizeChanged += (_, args) =>
        {
            // Leave room for both directory names and the instance name/version pair.
            bool split = args.NewSize.Width >= 480;
            if (_directories.IsVisible == split) return;
            bool restoreFocus = _directories.IsKeyboardFocusWithin || _directoryPicker.IsKeyboardFocusWithin;
            _directoryPicker.IsDropDownOpen = false;
            _directories.IsVisible = split;
            _directoryPicker.IsVisible = !split;
            _browser.ColumnDefinitions[0].Width = split ? new GridLength(2, GridUnitType.Star) : new GridLength(0);
            _browser.ColumnDefinitions[1].Width = split ? new GridLength(3, GridUnitType.Star) : GridLength.Star;
            if (restoreFocus) (split ? (Control)_directories : _directoryPicker).Focus();
        };
        DetachedFromVisualTree += (_, _) => CloseDetail();
    }

    private void OpenRepair()
    {
        if (!_context.IsPreview && _repair.IsEnabled && CurrentSelection() is { } instance &&
            TopLevel.GetTopLevel(this) is Window owner)
            UiOperation.Start(() => InstanceRepairWindow.ShowAsync(owner, _service, instance));
    }

    private void OpenResources()
    {
        if (_page is not null || !_resources.IsEnabled || _context.IsPreview ||
            CurrentSelection() is not { } instance || TopLevel.GetTopLevel(this) is not Window owner) return;
        _detailId = instance.Id;
        _page = new InstanceContentPage(_service, owner, _browseResources);
        ShowDetail(_page, instance.Name + " · 资源管理", _resources);
        _page.SetInstance(instance);
    }

    private void OpenSettings()
    {
        if (_detailId is not null || !_settings.IsEnabled || _context.IsPreview ||
            CurrentSelection() is not { } instance) return;
        _detailId = instance.Id;
        // The same shortcut may be mounted again after folding or a variant change.
        // Its draft belongs to the shortcut; other copies of this application edit independently.
        _drafts ??= this.FindAncestorOfType<ComponentView>() is { } component
            ? ShortcutDrafts.GetOrCreateValue(component.Item) : new();
        _settingsEditor = new InstanceLaunchSettingsEditor(_service, _drafts);
        _settingsEditor.ShowInstance(instance);
        ShowDetail(_settingsEditor, instance.Name + " · 启动设置", _settings);
    }

    // List rows are retained when just the overrides change. Start an editor from
    // the current committed instance, including saves made in another window.
    private GameInstance? CurrentSelection() => _instances.SelectedItem is GameInstance selected
        ? _service.Catalog.Instances.FirstOrDefault(item => item.Id == selected.Id) : null;

    private void ShowDetail(Control page, string title, Button opener)
    {
        var detail = new Grid { RowDefinitions = new RowDefinitions("32,*,Auto") };
        _detailHeading.Text = title;
        _detailHeading.TextTrimming = TextTrimming.CharacterEllipsis;
        detail.Children.Add(_detailHeading);
        SetRow(page, 1);
        detail.Children.Add(page);
        var back = PageStyles.Button("返回实例列表", "返回实例列表", () => { CloseDetail(); opener.Focus(); });
        SetRow(back, 2);
        back.HorizontalAlignment = HorizontalAlignment.Left;
        detail.Children.Add(back);
        _browser.IsVisible = false;
        Children.Add(detail);
        _owners = this.GetVisualAncestors().Prepend(this).ToArray();
        foreach (var ownerVisual in _owners) ownerVisual.PropertyChanged += VisibilityChanged;
        back.Focus();
    }

    public void CloseDetail()
    {
        if (_detailId is null) return;
        foreach (var owner in _owners) owner.PropertyChanged -= VisibilityChanged;
        _owners = [];
        var detail = (Grid)_detailHeading.Parent!;
        _page?.Dispose();
        _page = null;
        _settingsEditor = null;
        _detailId = null;
        Children.Remove(detail);
        detail.Children.Clear();
        _browser.IsVisible = true;
    }

    private void VisibilityChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == IsVisibleProperty && sender is Visual { IsVisible: false }) CloseDetail();
    }

    private void SelectDirectory(object? selected)
    {
        if (!_syncing && selected is string path) _context.Invoke("select-directory", path);
    }

    public void Refresh()
    {
        var catalog = _service.Catalog;
        if (_detailId is not null)
        {
            var pinned = catalog.Instances.FirstOrDefault(item => item.Id == _detailId);
            if (pinned is null || _service.IsReadBlocked) CloseDetail();
            else
            {
                _detailHeading.Text = pinned.Name + (_page is null ? " · 启动设置" : " · 资源管理");
                _page?.SetInstance(pinned);
                _settingsEditor?.Refresh(pinned);
            }
        }
        var directory = _service.SelectedGameDirectory;
        _syncing = true;
        try
        {
            if (!_paths.SequenceEqual(catalog.GameDirectories, WonderPath.Comparer))
            {
                _paths = catalog.GameDirectories.ToArray();
                _directories.ItemsSource = _directoryPicker.ItemsSource = _paths;
            }
            int index = Array.FindIndex(_paths, path => WonderPath.Comparer.Equals(path, directory));
            _directories.SelectedIndex = _directoryPicker.SelectedIndex = index;
            ToolTip.SetTip(_directoryPicker, directory);

            var items = catalog.Instances.Where(item => WonderPath.Comparer.Equals(item.GameDirectoryGroup, directory)).ToArray();
            if (!_items.Select(GameComponents.ChoiceKey).SequenceEqual(items.Select(GameComponents.ChoiceKey)))
            {
                _items = items;
                _instances.ItemsSource = _items;
            }
            _instances.SelectedIndex = Array.FindIndex(_items, item => item.Id == catalog.SelectedInstanceId);
            _empty.Text = directory is null ? "请在管理窗口添加游戏目录。" : "此目录暂无实例。";
            _empty.IsVisible = _items.Length == 0;
            _error.Text = _service.Error;
            _error.IsVisible = !string.IsNullOrWhiteSpace(_error.Text);
            ToolTip.SetTip(_error, _error.Text);
            bool available = !_context.IsPreview && !_service.IsReadBlocked && !_service.IsBusy;
            _directories.IsEnabled = _directoryPicker.IsEnabled = available && _paths.Length > 0;
            _instances.IsEnabled = available && _items.Length > 0;
            _rescan.IsEnabled = available && directory is not null;
            _settings.IsEnabled = _resources.IsEnabled = available && _instances.SelectedItem is GameInstance;
            _repair.IsEnabled = _settings.IsEnabled && _service.CanRepair;
        }
        finally { _syncing = false; }
    }
}
