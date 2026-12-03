// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.Workspace;
using Wonder.Application;
using Wonder.Core;
using Wonder.Infrastructure;
using Wonder.Desktop.Components;
using Wonder.UI.Avalonia;

namespace Wonder.Desktop;

public sealed partial class MainWindow : Window
{
    private readonly WorkspaceView _workspace;
    private readonly WorkspaceStore _store;
    private readonly string _workspacePath;
    private readonly Button _saveStatus;
    private ComponentLibraryWindow? _library;
    private string? _error;
    private bool _loadFailed;
    private readonly InstanceService _instances;
    private readonly AccountService _accounts;
    private AccountManagerWindow? _accountManager;
    private InstanceManagerWindow? _instanceManager;

    public MainWindow(string? workspacePath = null, string? settingsPath = null) : this(workspacePath, settingsPath, null) { }

    internal MainWindow(string? workspacePath, string? settingsPath, Action<WorkspaceDocument>? saveWorkspace)
    {
        Title = "奇想我的世界启动器 · Wonder Minecraft Launcher";
        Width = 1180;
        Height = 780;
        MinWidth = 760;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        WindowDecorations = WindowDecorations.BorderOnly;
        // Let the custom header reach the top edge while keeping Win32 resize hit testing.
        ExtendClientAreaToDecorationsHint = OperatingSystem.IsWindows();
        PageStyles.ApplyWindowTheme(this);
        FontFamily = new FontFamily(OperatingSystem.IsLinux()
            ? "Noto Sans CJK SC,Noto Sans CJK TC,WenQuanYi Micro Hei,DejaVu Sans,sans-serif"
            : "Microsoft YaHei UI,Microsoft YaHei,Segoe UI,sans-serif");
        WonderMark.ApplyIcon(this);
        _workspacePath = workspacePath ?? LauncherDataPaths.WorkspacePath;
        _store = new WorkspaceStore(_workspacePath);
        _settingsPath = settingsPath ?? (workspacePath is null ? LauncherDataPaths.SettingsPath : System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_workspacePath))!, "settings.json"));
        _settingsStore = new LauncherSettingsStore(_settingsPath);
        try
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_workspacePath))!);
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_settingsPath))!);
            if (workspacePath is null) EnsurePluginDirectory();
        }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or ArgumentException)
        {
            LauncherDiagnostics.Warn("CreateDataDirectory", ex);
            _error = $"数据目录创建失败。请检查启动器所在目录和写入权限后重启。\n{ex.Message}";
            _loadFailed = true;
        }
        WorkspaceDocument document;
        try { document = _store.Load(); }
        catch (Exception ex) when (ex is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or ArgumentException)
        {
            LauncherDiagnostics.Warn("ReadWorkspace", ex);
            document = WorkspaceDocument.CreateEmpty();
            _error = $"布局读取失败，原文件保留。\n{ex.Message}";
            _loadFailed = true;
        }
        document.EnsureLibrary();
        var dataDirectory = System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(_workspacePath))!;
        var accountStore = AccountStoreFactory.Create(dataDirectory);
        _accounts = new AccountService(accountStore, new MicrosoftAuthenticator(), new YggdrasilAuthenticator(),
            new AuthenticationServerDirectory(), new AuthenticationAdapterProvider(System.IO.Path.Combine(dataDirectory, "cache", "authentication")), loadImmediately: false);
        Opened += (_, _) => UiOperation.Start(_accounts.ReloadAsync, () => _workspaceStorageClosed);
        var gameFileOperations = new GameFileOperationCoordinator();
        _downloadEngine = new DownloadEngine();
        var catalog = new MinecraftDownloadCatalog(_downloadEngine, GetCurseForgeApiKey);
        _downloads = new DownloadService(catalog, System.IO.Path.Combine(dataDirectory, "downloads.json"),
            ImportDownloadedInstanceAsync, gameFileOperations);
        _instances = new InstanceService(new InstanceStore(System.IO.Path.Combine(dataDirectory, "instances.json")), new InstanceDiscovery(),
            new LocalGameLauncher(launcherVersion: LauncherBuildInfo.Version), System.IO.Path.Combine(dataDirectory, "cache"),
            new InstanceFileOperations(), _accounts, offerCrashReport: report => LaunchCrashWindow.OfferAsync(this, report), loadImmediately: false,
            fileCoordinator: gameFileOperations, repair: catalog, repairOptions: () => _downloads.Options,
            confirmLaunchRepair: (instance, reason, ct) => LaunchRepairConfirmationWindow.ConfirmAsync(this, instance, reason, ct));
        Opened += (_, _) => UiOperation.Start(async () =>
        {
            await _instances.ReloadAsync();
            if (IsVisible && !_waitingToClose && !_workspaceStorageClosed) await _instances.ReadRegisteredDirectoriesAsync();
        }, () => _workspaceStorageClosed);
        var registry = BuiltInComponents.CreateRegistry(() => _workspace!.OpenSettings(), dataDirectory);
        GameComponents.Register(registry, _instances, OpenInstanceManager, _accounts, BrowseInstanceResources);
        AccountComponents.Register(registry, _accounts, OpenAccountManager, _instances);
        DownloadComponents.Register(registry, _downloads, OpenDownloadCenter);
        _plugins = RegisterPluginComponents(registry, dataDirectory);
        _workspace = new WorkspaceView(document, dataDirectory, registry) { Margin = new Thickness(22, 20, 22, 22) };
        InitializeWorkspaceStorage(saveWorkspace ?? _store.Save);
        InitializePluginComponents();
        _workspace.Changed += WorkspaceChanged;
        _workspace.HelpRequested += (_, _) => UiOperation.Start(ShowHelpAsync, () => _workspaceStorageClosed);
        _workspace.ComponentLibraryRequested += OpenComponentLibrary;
        _workspace.SettingsRequested += OpenSettings;
        _workspace.ExternalDrag += HandleYggdrasilDrag;
        DragDrop.SetAllowDrop(this, true);
        DragDrop.AddDragEnterHandler(this, HandleYggdrasilDrag);
        DragDrop.AddDragOverHandler(this, HandleYggdrasilDrag);
        DragDrop.AddDropHandler(this, HandleYggdrasilDrag);
        Deactivated += (_, _) => _workspace.CancelGesture();
        Closed += (_, _) => { DisposeWorkspaceStorage(); _accounts.Cancel(); _downloadCenter?.Close(); _downloads.Dispose(); _downloadEngine.Dispose(); _workspace.DisposeComponents(); };
        RegisterPluginShutdown();
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty || e.Property == IsVisibleProperty)
                _workspace.SetRuntimeVisible(IsVisible && WindowState != WindowState.Minimized);
        };

        var layout = new Grid { RowDefinitions = new RowDefinitions("47,*"), Background = WonderMaterials.DesktopBackdrop };
        var backdropArt = new Border { Background = WonderMaterials.DiffusedLight, IsHitTestVisible = false };
        Grid.SetRow(backdropArt, 1);
        layout.Children.Add(backdropArt);
        var top = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*,Auto,Auto"), Background = WonderMaterials.MatteMetal };
        var brand = new Button { Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(22, 3), HorizontalContentAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Center };
        var brandContent = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, VerticalAlignment = VerticalAlignment.Center };
        brandContent.Children.Add(WonderMark.Create(30));
        var brandText = new StackPanel { Spacing = 2 };
        var wordmark = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        wordmark.Children.Add(new TextBlock { Text = "WONDER", FontFamily = new FontFamily("Bahnschrift,Segoe UI,sans-serif"), FontSize = 15, FontWeight = FontWeight.SemiBold, LetterSpacing = 1, Foreground = Palette.Text, VerticalAlignment = VerticalAlignment.Center });
        wordmark.Children.Add(new TextBlock { Text = "⌄", FontSize = 13, Foreground = Palette.Muted, VerticalAlignment = VerticalAlignment.Center });
        brandText.Children.Add(wordmark);
        brandText.Children.Add(new TextBlock { Text = "奇想启动器", FontSize = 11, Foreground = Palette.Muted });
        brandContent.Children.Add(brandText);
        brand.Content = brandContent;
        ToolTip.SetTip(brand, "工作区菜单 · 添加功能区与组件");
        brand.Click += (_, _) => { brand.ContextMenu = _workspace.CreateWorkspaceMenu(); brand.ContextMenu.Open(brand); };
        top.Children.Add(brand);
        var dragSpace = new Border { Background = Brushes.Transparent };
        Grid.SetColumn(dragSpace, 1);
        dragSpace.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
            if (e.ClickCount == 2) ToggleMaximize();
            else BeginMoveDrag(e);
        };
        top.Children.Add(dragSpace);
        _saveStatus = new Button { Foreground = Palette.Muted, Background = Brushes.Transparent, BorderThickness = new Thickness(0), FontSize = 10, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 18, 0) };
        _saveStatus.Click += (_, _) =>
        {
            if (_closeError != null) UiOperation.Start(ShowCloseErrorAsync, () => _workspaceStorageClosed);
            else if (_settingsError != null) OpenSettings();
            else if (_error != null) UiOperation.Start(ShowStorageErrorAsync, () => _workspaceStorageClosed);
            else UiOperation.Start(ShowHelpAsync, () => _workspaceStorageClosed);
        };
        ToolTip.SetTip(_saveStatus, "点击查看操作说明或存储状态");
        Grid.SetColumn(_saveStatus, 2);
        top.Children.Add(_saveStatus);
        var windowButtons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Stretch };
        windowButtons.Children.Add(WindowButton("最小化", () => WindowState = WindowState.Minimized, WindowGlyph.Glyph.Minimize).Button);
        var maximizeButton = WindowButton("最大化 / 还原", ToggleMaximize, WindowGlyph.Glyph.Maximize);
        windowButtons.Children.Add(maximizeButton.Button);
        windowButtons.Children.Add(WindowButton("关闭", Close, WindowGlyph.Glyph.Close, danger: true).Button);
        PropertyChanged += (_, e) =>
        {
            if (e.Property == WindowStateProperty)
                maximizeButton.Glyph.Kind = WindowState == WindowState.Maximized ? WindowGlyph.Glyph.Restore : WindowGlyph.Glyph.Maximize;
        };
        Grid.SetColumn(windowButtons, 3);
        top.Children.Add(windowButtons);
        layout.Children.Add(new Border { BorderBrush = WonderMaterials.GlassRim, BorderThickness = new Thickness(0, 0, 0, 1), Child = top });
        Grid.SetRow(_workspace, 1);
        layout.Children.Add(_workspace);
        Content = new Border { BorderBrush = Palette.Line, BorderThickness = new Thickness(1), Child = layout };
        InitializeSettings();
        UpdateStorageStatus();
        Opened += PlayDesktopEntrance;
    }

    /// <summary>
    /// A window control built from a stroked vector glyph rather than a text character, so it is
    /// optically centred in its box and scales with the surface instead of depending on font metrics.
    /// </summary>
    private (Button Button, WindowGlyph Glyph) WindowButton(string tip, Action action, WindowGlyph.Glyph kind, bool danger = false)
    {
        // A custom-rendered Control measures to zero unless it is given a size, so the glyph would
        // never reach Render; the box also sets the scale the glyph proportions itself against.
        var glyph = new WindowGlyph(kind) { IsHitTestVisible = false, Width = 46, Height = 46, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
        var surface = new Border
        {
            Background = Brushes.Transparent,
            CornerRadius = new CornerRadius(8),
            Child = glyph,
        };
        var button = new Button
        {
            Content = surface,
            Width = 46,
            Height = 46,
            Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Stretch,
            VerticalContentAlignment = VerticalAlignment.Stretch,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
        };
        SurfaceFeedback.Attach(surface, WonderMotion.Clock);
        ToolTip.SetTip(button, tip);
        Avalonia.Automation.AutomationProperties.SetName(button, tip);
        button.Click += (_, _) => action();
        button.PropertyChanged += (_, e) =>
        {
            if (e.Property != IsPointerOverProperty && e.Property != Button.IsPressedProperty) return;
            var active = button.IsPointerOver || button.IsPressed;
            surface.Background = button.IsPressed ? Palette.Pressed : active ? Palette.Hover : Brushes.Transparent;
            glyph.Stroke = active ? (danger ? Palette.Error : Palette.Text) : Palette.Muted;
            glyph.InvalidateVisual();
        };
        return (button, glyph);
    }

    private void ToggleMaximize() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OpenComponentLibrary()
    {
        _workspace.CancelGesture();
        if (_library != null)
        {
            if (_library.WindowState == WindowState.Minimized) _library.WindowState = WindowState.Normal;
            _library.Activate();
            return;
        }
        _library = new ComponentLibraryWindow(_workspace, _workspace.Document.Library.ToArray()) { FontFamily = FontFamily };
        _library.Closed += (_, _) => _library = null;
        _library.Show(this);
        // Leave part of the workspace exposed so the source and destination can
        // be used together immediately, including on a single monitor.
        var screen = Screens.ScreenFromWindow(this)?.WorkingArea;
        var position = this.PointToScreen(new Point(Math.Max(0, Bounds.Width - _library.Width), 86));
        if (screen is { } available)
            position = new PixelPoint(Math.Clamp(position.X, available.X, Math.Max(available.X, available.Right - (int)(_library.Width * RenderScaling))),
                Math.Clamp(position.Y, available.Y, Math.Max(available.Y, available.Bottom - (int)(_library.Height * RenderScaling))));
        _library.Position = position;
    }

    private void OpenInstanceManager()
    {
        _workspace.CancelGesture();
        if (_instanceManager is not null)
        {
            if (_instanceManager.WindowState == WindowState.Minimized) _instanceManager.WindowState = WindowState.Normal;
            _instanceManager.Activate(); return;
        }
        _instanceManager = new InstanceManagerWindow(_instances, initialLayout: _settings.InstanceLayout,
            layoutChanged: layout => ChangeSettings(_settings with { InstanceLayout = layout }),
            browseResources: BrowseInstanceResources, downloadService: _downloads) { FontFamily = FontFamily };
        _instanceManager.Closed += (_, _) => _instanceManager = null;
        _instanceManager.Show(this);
    }

    private void BrowseInstanceResources(string instance, InstanceContentKind kind)
    {
        OpenDownloadCenter();
        _downloadCenter?.BrowseInstanceResources(instance, kind);
    }

    private void HandleYggdrasilDrag(object? sender, DragEventArgs e)
    {
        if (_waitingToClose || _accounts.IsBusy || _accounts.IsReadBlocked ||
            !e.DragEffects.HasFlag(DragDropEffects.Copy) || YggdrasilServerDrop.GetAddress(e.DataTransfer) is not { } address)
        {
            e.DragEffects = DragDropEffects.None;
            return;
        }

        e.DragEffects = DragDropEffects.Copy;
        e.Handled = true;
        if (e.RoutedEvent != DragDrop.DropEvent) return;
        OpenAccountManager();
        _accountManager?.ImportYggdrasilAddress(address);
    }

    private void OpenAccountManager()
    {
        _workspace.CancelGesture();
        if (_accountManager is not null)
        {
            if (_accountManager.WindowState == WindowState.Minimized) _accountManager.WindowState = WindowState.Normal;
            _accountManager.Activate(); return;
        }
        _accountManager = new AccountManagerWindow(_accounts, _instances.Catalog.OfflineUsername, instances: _instances,
            defaultSkinDownload: DefaultSkinTextureReader.ReadOfficialAsync) { FontFamily = FontFamily };
        _accountManager.Closed += (_, _) => _accountManager = null;
        _accountManager.Show(this);
    }

    private void UpdateStorageStatus()
    {
        _saveStatus.Content = _waitingToClose ? "等待本地操作完成…" :
            _closeError != null ? _error != null ? "工作区未保存 · 点击查看" : "关闭未完成 · 点击查看" :
            _settingsError != null ? "设置存储异常 · 点击查看" :
            _error != null ? "工作区未保存 · 点击查看" : "WONDER  /  " + LauncherBuildInfo.Version;
        _saveStatus.Foreground = _error == null && _settingsError == null && _closeError == null ? Palette.Muted : Palette.Error;
    }

    private Task ShowHelpAsync()
    {
        var text = "框架只保留顶栏，其余内容都可自由布置。\n\n" +
            $"功能区：长按顶边栏 {_settings.HoldDelayMilliseconds} 毫秒后拖动；目标区四边用于上下左右摆放，中央用于交换，按预览松开确认。\n" +
            "改名：右键功能区或侧边栏，选择“重命名功能区…”，Enter 保存、Esc 取消，名称随布局保存。\n" +
            "序号：默认隐藏，可在设置的“工作区”中开启“显示功能区序号”。\n" +
            "大小：整条分隔边均可选中，按住鼠标直接拖动，无需长按。\n" +
            "布局：右键选择左右或上下拆分；外缘功能区可从菜单收起为左、右、顶部或底部侧栏。\n" +
            "侧边栏：把框架边缘的功能区拖小即可收起，悬停按固定厚度展开并压缩邻区。\n" +
            "恢复：展开后拖动朝向工作区的边向内放大，松开恢复普通功能区。\n" +
            "组件：短按按钮操作，长按后可在本区或跨功能区移动。\n" +
            "定位：右键“拖动工作区中心”，拖动画布平移原点与组件；十字轴显示原点，离屏箭头提示方向。Esc 退出，右键可重置中心或整理组件。\n" +
            "组件大小：个性化设置统一缩放桌面组件（50%–200%），组件中心位置不变。\n" +
            "网格：个性化设置开启组件网格对齐，以功能区原点划分 20 DIP 方格，拖放对齐边缘；特殊自由移动插件可不吸附。\n" +
            "取消：按 Esc 或切换窗口；移动组件/换区时在工作区外松开也会取消。\n\n" +
            "提示：鼠标按住或跨窗口拖放时，悬浮提示暂停显示；操作提示继续保留。\n\n" +
            "组件库：独立窗口，可直接操作应用；拖到功能区创建快捷方式，所有入口共享状态，移除快捷方式不会删除应用。\n" +
            "移除：把功能区组件长按拖回组件库页面并松开，或使用组件右键菜单。\n" +
            "Tab 切换按钮，Enter / 空格操作，F1 打开说明，Shift+F10 打开菜单。\n\n" +
            "设置：通过桌面快捷方式、组件库或工作区菜单打开；外观和交互修改即时生效、自动保存。\n\n" +
            "布局文件：\n" + _workspacePath + "\n\n设置文件：\n" + _settingsPath;
        return ShowMessage("工作区操作", text);
    }

    private Task ShowStorageErrorAsync() => ShowMessage("布局存储", (_error ?? "布局已保存。") + "\n\n" + _workspacePath + (_loadFailed ? "\n\n当前会话允许体验，但不会写回原文件。请备份并移走该文件后重启，重新创建布局。" : "\n\n检查目录写入权限后点击重试保存，或继续编辑后自动重试。"), _loadFailed ? null : RetryWorkspaceSave);

    private Task ShowCloseErrorAsync() => ShowMessage("关闭未完成", _closeError + "\n\n" + _error,
        Close, "重试关闭", ForceClose);

    private async Task ShowMessage(string title, string message, Action? retry = null, string retryLabel = "重试保存", Action? forceClose = null)
    {
        var dialog = new Window { Title = title, Width = 570, Height = 470, CanResize = false, WindowStartupLocation = WindowStartupLocation.CenterOwner, FontFamily = FontFamily };
        PageStyles.ApplyWindowTheme(dialog);
        WonderMark.ApplyIcon(dialog);
        var stack = new StackPanel { Margin = new Thickness(28), Spacing = 18 };
        stack.Children.Add(PageStyles.DialogTitle(title));
        var explanation = PageStyles.Hint(message);
        explanation.FontSize = UI.WonderDesignTokens.LabelSize;
        explanation.LineHeight = 23;
        stack.Children.Add(explanation);
        if (retry is not null)
        {
            var retryButton = new Button { Content = retryLabel, HorizontalAlignment = HorizontalAlignment.Right };
            retryButton.Click += (_, _) => { dialog.Close(); retry(); };
            stack.Children.Add(retryButton);
        }
        if (forceClose is not null)
        {
            var forceButton = new Button { Content = "强制退出", HorizontalAlignment = HorizontalAlignment.Right, Foreground = Palette.Error };
            forceButton.Click += (_, _) => { dialog.Close(); forceClose(); };
            stack.Children.Add(forceButton);
        }
        var close = new Button { Content = "知道了", HorizontalAlignment = HorizontalAlignment.Right };
        close.Click += (_, _) => dialog.Close();
        stack.Children.Add(close);
        dialog.Content = new ScrollViewer { Content = stack };
        await dialog.ShowDialog(this);
    }
}
