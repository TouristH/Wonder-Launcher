// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Wonder.Application;
using Wonder.Core;
using Wonder.UI;
using Wonder.UI.Avalonia;
using Wonder.Workspace;
using ResourceProvider = Wonder.Core.ResourceProvider;

namespace Wonder.Desktop;

internal sealed class SettingsWindow : ToolWindow
{
    internal static readonly string[] ThemeNames = ["跟随系统", "深色", "浅色"];
    internal static readonly string[] AccentNames = ["薄荷绿", "晴空蓝", "琥珀金", "蔷薇粉"];
    internal static readonly string[] StyleNames = ["磨砂玻璃", "扁平纯色"];
    private LauncherSettings _settings;
    private bool _updating;
    private readonly Action<LauncherSettings> _change;
    private readonly StackPanel _editor;
    private readonly ComboBox _theme;
    private readonly ComboBox _interfaceStyle;
    private readonly ComboBox _motionMode;
    private readonly Slider _motionSpeed;
    private readonly ComboBox _accent;
    private readonly ComboBox _downloadSource;
    private readonly ComboBox? _resourceProvider;
    private readonly Slider _downloadFiles, _downloadConnections, _downloadRetries;
    private readonly ToggleSwitch _showAreaNumbers;
    private readonly ToggleSwitch _snapComponentsToGrid;
    private readonly ToggleSwitch _showDailyStartupLogo;
    private readonly ComboBox _startupLogoAnimation;
    private StartupLogoPreviewWindow? _startupLogoPreview;
    private readonly Slider _padding, _componentScale, _hold, _extent, _closeDelay;
    private readonly StatusTextBlock _status;
    private readonly TextBlock _error, _resetDescription;
    private readonly Border _errorBanner, _confirmation;
    private readonly List<NavigationCardButton> _categoryButtons = [];
    private readonly StackPanel _personalizationPage;
    private readonly StackPanel _launcherPage;
    private readonly Control _gamePage;
    private readonly Border _footer;
    private readonly Control _gameFooter;
    private readonly ScrollViewer _scroll;
    private readonly Expander _storage;
    private readonly TextBlock _pageTitle, _pageDescription;
    private string? _storageError;

    public SettingsWindow(LauncherSettings settings, string path, Action<LauncherSettings> change, Action reset, Action retry, InstanceService? instances = null,
        Func<string?, bool>? setCurseForgeKey = null, bool hasCurseForgeKey = false, bool showCurseForge = DownloadCenterWindow.ShowCurseForgeByDefault)
    {
        _settings = settings;
        _change = change;
        Title = "设置 · Wonder Launcher";
        Width = 980;
        Height = 760;
        MinWidth = 800;
        MinHeight = 520;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        PageStyles.ApplyWindowTheme(this);
        WonderMark.ApplyIcon(this);
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto") };
        var heading = new StackPanel { Margin = new Thickness(24, 24, 24, 20), Spacing = 6 };
        heading.Children.Add(PageStyles.PageTitle("设置"));
        heading.Children.Add(PageStyles.Hint("按类别调整启动器、游戏和工作区外观。"));
        layout.Children.Add(heading);

        var columns = new Grid { ColumnDefinitions = new ColumnDefinitions("220,*"), Margin = new Thickness(24, 0, 24, 0) };
        var navigation = new StackPanel { Spacing = 12, Margin = new Thickness(0, 0, 20, 20) };
        var titles = new[] { "个性化设置", "游戏全局设置", "启动器设置" };
        var descriptions = new[] { "外观、组件与工作区交互", "Java、内存与启动参数", "下载源、并发与失败重试" };
        for (var index = 0; index < titles.Length; index++)
        {
            var category = index;
            var button = new NavigationCardButton(WonderMotion.Clock, titles[index], titles[index], descriptions[index], null, () => SelectCategory(category));
            _categoryButtons.Add(button); navigation.Children.Add(button);
        }
        columns.Children.Add(navigation);
        var body = new StackPanel { Margin = new Thickness(0, 0, 0, 24), Spacing = 18 };
        _pageTitle = PageStyles.PageTitle("");
        _pageDescription = PageStyles.Hint("");
        body.Children.Add(_pageTitle); body.Children.Add(_pageDescription);
        _error = PageStyles.Error();
        _error.Name = "SettingsError";
        var errorStack = new StackPanel { Spacing = 12 };
        errorStack.Children.Add(_error);
        var retryButton = new Button { Content = "重试", HorizontalAlignment = HorizontalAlignment.Left };
        AutomationProperties.SetName(retryButton, "重试设置存储");
        retryButton.Click += (_, _) => retry();
        errorStack.Children.Add(retryButton);
        _errorBanner = PageStyles.Card(errorStack);
        _errorBanner.BorderBrush = Palette.Error;
        _errorBanner.IsVisible = false;
        body.Children.Add(_errorBanner);
        _editor = new StackPanel { Spacing = 18 };
        body.Children.Add(_editor);
        _personalizationPage = new StackPanel { Spacing = 18 };
        _editor.Children.Add(_personalizationPage);
        _launcherPage = new StackPanel { Spacing = 18 };
        _editor.Children.Add(_launcherPage);
        if (instances is not null)
        {
            var gameEditor = new GlobalGameSettingsEditor(instances);
            _gamePage = gameEditor;
            _gameFooter = gameEditor.Footer;
            Closed += (_, _) => gameEditor.Dispose();
        }
        else { _gamePage = PageStyles.Card(PageStyles.Hint("游戏实例服务尚未就绪。")); _gameFooter = new Border(); }
        body.Children.Add(_gamePage);

        var appearance = Section("外观", "整个启动器共用一套外观，包括已打开的组件窗口。");
        _theme = Choice("主题", ThemeNames);
        _theme.SelectionChanged += (_, _) => Change(_settings with { Theme = (LauncherTheme)_theme.SelectedIndex });
        appearance.Children.Add(ChoiceRow("主题", _theme));
        _interfaceStyle = Choice("界面风格", StyleNames);
        _interfaceStyle.ItemTemplate = new FuncDataTemplate<string>((label, _) => StyleChoice(label, label == StyleNames[(int)InterfaceStyle.FrostedGlass]));
        _interfaceStyle.SelectionChanged += (_, _) =>
        {
            if (_interfaceStyle.SelectedIndex >= 0)
                Change(_settings with { InterfaceStyle = (InterfaceStyle)_interfaceStyle.SelectedIndex });
        };
        appearance.Children.Add(ChoiceRow("界面风格", _interfaceStyle));
        _accent = Choice("强调色", AccentNames);
        _accent.SelectionChanged += (_, _) => Change(_settings with { Accent = (AccentColor)_accent.SelectedIndex });
        appearance.Children.Add(ChoiceRow("强调色", _accent));
        _motionMode = Choice("动效模式", ["标准", "减少动态", "关闭动画"]);
        _motionMode.SelectionChanged += (_, _) =>
        {
            if (_motionMode.SelectedIndex >= 0)
                Change(_settings with { MotionMode = (MotionMode)_motionMode.SelectedIndex });
        };
        appearance.Children.Add(ChoiceRow("动效模式", _motionMode));
        _motionSpeed = Range(appearance, "动画速度", "控制工作区过渡、窗口和组件反馈的播放速度。100% 为原速。",
            MotionPolicy.MinimumSpeedPercent, MotionPolicy.MaximumSpeedPercent, 10, "%", value => _settings with { MotionSpeedPercent = value });
        _showDailyStartupLogo = new ToggleSwitch { OnContent = "开启", OffContent = "关闭" };
        AutomationProperties.SetName(_showDailyStartupLogo, "每日首次启动显示 Logo");
        _showDailyStartupLogo.IsCheckedChanged += (_, _) => Change(_settings with { ShowDailyStartupLogo = _showDailyStartupLogo.IsChecked == true });
        appearance.Children.Add(ChoiceRow("每日首次启动显示 Logo", _showDailyStartupLogo));
        appearance.Children.Add(PageStyles.Hint("按本机日期，每天第一次打开时在进入桌面前显示当前主题色的 Wonder 标志。"));
        _startupLogoAnimation = Choice("开场动画样式", ["A · 停稳闪星", "B · 碎星剥落"]);
        _startupLogoAnimation.SelectionChanged += (_, _) =>
        {
            if (_startupLogoAnimation.SelectedIndex >= 0)
                Change(_settings with { StartupLogoAnimation = (StartupLogoAnimation)_startupLogoAnimation.SelectedIndex });
        };
        appearance.Children.Add(ChoiceRow("开场动画样式", _startupLogoAnimation));
        var compareStartup = PageStyles.Button("对比预览", "对比预览开场动画", OpenStartupLogoPreview);
        compareStartup.HorizontalAlignment = HorizontalAlignment.Left;
        appearance.Children.Add(compareStartup);
        _personalizationPage.Children.Add(PageStyles.Card(appearance));

        var workspace = Section("工作区", "保留自由布置，让拖动更顺手。");
        _showAreaNumbers = new ToggleSwitch { OnContent = "开启", OffContent = "关闭" };
        AutomationProperties.SetName(_showAreaNumbers, "显示功能区序号");
        _showAreaNumbers.IsCheckedChanged += (_, _) => Change(_settings with { ShowAreaNumbers = _showAreaNumbers.IsChecked == true });
        workspace.Children.Add(ChoiceRow("显示功能区序号", _showAreaNumbers));
        _snapComponentsToGrid = new ToggleSwitch { OnContent = "开启", OffContent = "关闭" };
        AutomationProperties.SetName(_snapComponentsToGrid, "组件网格对齐");
        _snapComponentsToGrid.IsCheckedChanged += (_, _) => Change(_settings with { SnapComponentsToGrid = _snapComponentsToGrid.IsChecked == true });
        workspace.Children.Add(ChoiceRow("组件网格对齐", _snapComponentsToGrid));
        workspace.Children.Add(PageStyles.Hint("以功能区坐标原点划分 20 DIP 方格，随组件整体大小缩放；拖放时对齐组件边缘，现有位置保持不变。特殊自由拖动组件可不吸附。"));
        _componentScale = Range(workspace, "组件整体大小", "统一缩放桌面与侧边栏中的组件内容；100% 为原始大小", 50, 200, 10, "%", value => _settings with { ComponentScalePercent = value });
        _padding = Range(workspace, "工作区留白", "功能区与窗口边缘之间的距离", 0, 40, 2, "DIP", value => _settings with { WorkspacePadding = value });
        _personalizationPage.Children.Add(PageStyles.Card(workspace));
        var interaction = Section("工作区交互", "调整组件和功能区的移动手感。");
        _hold = Range(interaction, "长按拖动时间", "短按打开组件，长按后移动组件或功能区",
            LauncherSettings.MinimumHoldDelayMilliseconds, LauncherSettings.MaximumHoldDelayMilliseconds, 10, "ms",
            value => _settings with { HoldDelayMilliseconds = value });
        _personalizationPage.Children.Add(PageStyles.Card(interaction));

        var sidebar = Section("侧边栏", "悬停展开，离开后自动收起。");
        _extent = Range(sidebar, "侧边栏展开尺寸", "左右侧栏为宽度，上下侧栏为高度；空间不足时自动缩小", 200, 600, 20, "DIP", value => _settings with { SidebarExtent = value });
        _closeDelay = Range(sidebar, "侧边栏收起延迟", "移出侧栏后等待多久收起，拖动期间保持展开", 100, 1000, 20, "ms", value => _settings with { SidebarCloseDelayMilliseconds = value });
        _personalizationPage.Children.Add(PageStyles.Card(sidebar));

        var downloads = Section("下载与网络", "新下载和列表刷新使用当前策略；进行中的任务保留开始时的设置。");
        _downloadSource = Choice("下载源", ["自动（镜像优先）", "官方源", "BMCLAPI 镜像"]);
        _downloadSource.SelectionChanged += (_, _) => { if (_downloadSource.SelectedIndex >= 0) Change(_settings with { DownloadSource = (DownloadSource)_downloadSource.SelectedIndex }); };
        downloads.Children.Add(ChoiceRow("游戏下载源", _downloadSource));
        downloads.Children.Add(PageStyles.Hint("版本清单和校验信息始终来自官方。自动与 BMCLAPI 优先通过镜像传输受支持的文件，失败后回退官方。"));
        if (showCurseForge)
        {
            _resourceProvider = Choice("默认资源平台", ["Modrinth", "CurseForge"]);
            _resourceProvider.SelectionChanged += (_, _) =>
            {
                if (_resourceProvider.SelectedIndex >= 0) Change(_settings with { DefaultResourceProvider = (ResourceProvider)_resourceProvider.SelectedIndex });
            };
            downloads.Children.Add(ChoiceRow("默认资源平台", _resourceProvider));
            if (setCurseForgeKey is not null) AddCurseForgeKeyField(downloads, setCurseForgeKey, hasCurseForgeKey);
        }
        _downloadFiles = Range(downloads, "并发文件数", "同时传输的游戏依赖与资源文件数量", 1, 32, 1, "个", value => _settings with { ConcurrentDownloads = value });
        _downloadConnections = Range(downloads, "单文件连接数", "大文件支持分段时使用多个连接；服务器不支持时自动降级", 1, 16, 1, "个", value => _settings with { DownloadConnections = value });
        _downloadRetries = Range(downloads, "失败重试次数", "连接或校验失败后自动重试的次数", 0, 8, 1, "次", value => _settings with { DownloadRetries = value });
        _launcherPage.Children.Add(PageStyles.Card(downloads));

        var storage = new StackPanel { Spacing = 8 };
        storage.Children.Add(PageStyles.Hint("设置仅保存在此设备。恢复默认设置不会清空功能区和快捷方式。"));
        storage.Children.Add(PageStyles.Code(path, selectable: true));
        _storage = new Expander { Header = "本地设置文件", Content = storage, HorizontalAlignment = HorizontalAlignment.Stretch };
        body.Children.Add(_storage);
        _scroll = new ScrollViewer { Content = body, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Grid.SetColumn(_scroll, 1); columns.Children.Add(_scroll);
        Grid.SetRow(columns, 1);
        layout.Children.Add(columns);

        var footer = new StackPanel { Spacing = 12, Margin = new Thickness(24, 14, 24, 18) };
        var confirmation = new StackPanel { Spacing = 10 };
        _resetDescription = PageStyles.Hint("");
        confirmation.Children.Add(_resetDescription);
        var confirmActions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 10 };
        var confirm = new Button { Content = "确认恢复" };
        AutomationProperties.SetName(confirm, "确认恢复默认设置");
        var cancel = new Button { Content = "取消" };
        confirmActions.Children.Add(confirm);
        confirmActions.Children.Add(cancel);
        confirmation.Children.Add(confirmActions);
        _confirmation = PageStyles.Card(confirmation);
        _confirmation.IsVisible = false;
        confirm.Click += (_, _) => { _confirmation.IsVisible = false; reset(); };
        cancel.Click += (_, _) => _confirmation.IsVisible = false;
        footer.Children.Add(_confirmation);
        var footerRow = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto") };
        _status = new StatusTextBlock { Name = "SettingsStatus", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 16, 0) };
        footerRow.Children.Add(_status);
        var restore = new Button { Content = "恢复默认设置" };
        AutomationProperties.SetName(restore, "恢复默认设置");
        restore.Click += (_, _) => _confirmation.IsVisible = !_confirmation.IsVisible;
        Grid.SetColumn(restore, 1);
        footerRow.Children.Add(restore);
        footer.Children.Add(footerRow);
        _footer = new Border { Background = Palette.Header, BorderBrush = Palette.Line, BorderThickness = new Thickness(0, 1, 0, 0), Child = footer };
        Grid.SetRow(_footer, 2);
        layout.Children.Add(_footer);
        Grid.SetRow(_gameFooter, 2); layout.Children.Add(_gameFooter);
        Content = layout;
        Closed += (_, _) => _startupLogoPreview?.Close();
        SetValues(settings);
        UpdateStatus(null, false);
        SelectCategory(0);
        KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            if (_confirmation.IsVisible) _confirmation.IsVisible = false;
            else Close();
            e.Handled = true;
        };
    }

    public void SetValues(LauncherSettings settings)
    {
        _updating = true;
        try
        {
            _settings = settings;
            _theme.SelectedIndex = (int)settings.Theme;
            _interfaceStyle.SelectedIndex = (int)settings.InterfaceStyle;
            _accent.SelectedIndex = (int)settings.Accent;
            _motionMode.SelectedIndex = (int)settings.MotionMode;
            _motionSpeed.Value = settings.MotionSpeedPercent;
            _motionSpeed.IsEnabled = settings.MotionMode != MotionMode.Off;
            _showDailyStartupLogo.IsChecked = settings.ShowDailyStartupLogo;
            _startupLogoAnimation.SelectedIndex = (int)settings.StartupLogoAnimation;
            _startupLogoPreview?.SetSelected(settings.StartupLogoAnimation);
            _showAreaNumbers.IsChecked = settings.ShowAreaNumbers;
            _snapComponentsToGrid.IsChecked = settings.SnapComponentsToGrid;
            _padding.Value = settings.WorkspacePadding;
            _componentScale.Value = settings.ComponentScalePercent;
            _hold.Value = settings.HoldDelayMilliseconds;
            _extent.Value = settings.SidebarExtent;
            _closeDelay.Value = settings.SidebarCloseDelayMilliseconds;
            _downloadSource.SelectedIndex = (int)settings.DownloadSource;
            if (_resourceProvider is not null) _resourceProvider.SelectedIndex = (int)settings.DefaultResourceProvider;
            _downloadFiles.Value = settings.ConcurrentDownloads;
            _downloadConnections.Value = settings.DownloadConnections;
            _downloadRetries.Value = settings.DownloadRetries;
        }
        finally { _updating = false; }
    }

    public void UpdateStatus(string? error, bool readBlocked)
    {
        _storageError = error;
        _errorBanner.IsVisible = error != null && !_gamePage.IsVisible;
        _error.Text = error;
        _editor.IsEnabled = !readBlocked;
        _status.Text = error == null ? "已应用 · 更改自动保存在此设备" : readBlocked ? "读取失败 · 原文件已保留" : "已应用到当前会话 · 尚未保存";
        _status.IsError = error is not null;
        _resetDescription.Text = readBlocked
            ? "恢复默认设置将覆盖无法读取的设置文件。功能区和快捷方式保持原样。"
            : "将外观、交互和下载参数恢复为默认值。功能区和快捷方式保持原样。";
    }

    public void ShowLauncherSettings() => SelectCategory(2);

    internal void ShowGameMemorySettings()
    {
        SelectCategory(1);
        UpdateLayout();
        if (_gamePage is GlobalGameSettingsEditor editor) editor.ShowMemorySettings();
    }

    private void OpenStartupLogoPreview()
    {
        if (_startupLogoPreview is not null)
        {
            if (_startupLogoPreview.WindowState == WindowState.Minimized) _startupLogoPreview.WindowState = WindowState.Normal;
            _startupLogoPreview.Activate();
            return;
        }
        var preview = new StartupLogoPreviewWindow(_settings.StartupLogoAnimation, animation =>
        {
            Change(_settings with { StartupLogoAnimation = animation });
            SetValues(_settings);
        }) { FontFamily = FontFamily };
        _startupLogoPreview = preview;
        preview.Closed += (_, _) => { if (ReferenceEquals(_startupLogoPreview, preview)) _startupLogoPreview = null; };
        preview.Show(this);
    }

    private void AddCurseForgeKeyField(StackPanel downloads, Func<string?, bool> setKey, bool hasKey)
    {
        var keyInput = new TextBox { PasswordChar = '●', PlaceholderText = "CurseForge API 密钥", MaxLength = 1024 };
        AutomationProperties.SetName(keyInput, "CurseForge API 密钥");
        var status = PageStyles.Hint("");
        var apply = new Button { Content = "本次使用", IsEnabled = false };
        var clear = new Button { Content = "清除本次密钥" };
        var official = new Button { Content = "API 密钥申请说明" };
        var closed = false;
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { apply, clear, official } };
        void UpdateKeyStatus(bool configured) => status.Text = configured ? "已配置 CurseForge API 密钥。" : "CurseForge 官方 API 需要密钥。";
        void SetKey(string? value)
        {
            try
            {
                UpdateKeyStatus(setKey(value));
                keyInput.Text = "";
            }
            catch (ArgumentException error) { status.Text = error.Message; }
        }
        keyInput.TextChanged += (_, _) => apply.IsEnabled = !string.IsNullOrWhiteSpace(keyInput.Text);
        apply.Click += (_, _) => SetKey(keyInput.Text);
        clear.Click += (_, _) => SetKey(null);
        official.Click += (_, _) => UiOperation.Start(async () =>
        {
            try
            {
                if (!await Launcher.LaunchUriAsync(new Uri("https://support.curseforge.com/support/solutions/articles/9000208346-about-the-curseforge-api-and-how-to-apply-for-a-key")) && !closed)
                    status.Text = "无法打开 CurseForge API 说明。";
            }
            catch (Exception error) when (error is InvalidOperationException or NotSupportedException)
            {
                Wonder.Core.LauncherDiagnostics.Warn("OpenCurseForgeApiHelp", error);
                if (!closed) status.Text = "无法打开 CurseForge API 说明。";
            }
        }, () => closed);
        Closed += (_, _) => { closed = true; keyInput.Text = ""; };
        UpdateKeyStatus(hasKey);
        downloads.Children.Add(keyInput);
        downloads.Children.Add(buttons);
        downloads.Children.Add(status);
        downloads.Children.Add(PageStyles.Hint("输入的密钥仅用于本次启动。长期使用可在启动前设置 WONDER_CURSEFORGE_API_KEY。"));
    }

    private void SelectCategory(int index)
    {
        _gamePage.IsVisible = index == 1;
        _personalizationPage.IsVisible = index == 0;
        _launcherPage.IsVisible = index == 2;
        _editor.IsVisible = index != 1;
        _footer.IsVisible = index != 1;
        _gameFooter.IsVisible = index == 1;
        _storage.IsVisible = index != 1;
        _errorBanner.IsVisible = index != 1 && _storageError is not null;
        _confirmation.IsVisible = false;
        _pageTitle.Text = index switch { 1 => "游戏全局设置", 2 => "启动器设置", _ => "个性化设置" };
        _pageDescription.Text = index == 1 ? "为所有实例设置共同的启动偏好，保存后在下次启动时生效。" : "更改立即生效，并自动保存在此设备。";
        for (var i = 0; i < _categoryButtons.Count; i++) _categoryButtons[i].Selected = i == index;
        _scroll.Offset = default;
    }

    private void Change(LauncherSettings settings)
    {
        if (_updating || settings == _settings) return;
        settings.Validate();
        _settings = settings;
        _startupLogoPreview?.SetSelected(settings.StartupLogoAnimation);
        _change(settings);
    }

    private Slider Range(StackPanel section, string title, string description, int minimum, int maximum, int step, string unit, Func<int, LauncherSettings> update)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 8, 0, 0) };
        var label = PageStyles.Label(title);
        label.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(label);
        var valueLabel = new TextBlock { Foreground = Palette.Accent, FontSize = 13, FontFamily = PageStyles.MonoFamily, VerticalAlignment = VerticalAlignment.Center };
        Grid.SetColumn(valueLabel, 1);
        row.Children.Add(valueLabel);
        section.Children.Add(row);
        var slider = new Slider { Minimum = minimum, Maximum = maximum, TickFrequency = step, IsSnapToTickEnabled = true, SmallChange = step, LargeChange = step * 2, MinHeight = 30 };
        AutomationProperties.SetName(slider, title);
        slider.ValueChanged += (_, _) =>
        {
            var value = (int)Math.Round(slider.Value);
            valueLabel.Text = $"{value} {unit}";
            Change(update(value));
        };
        valueLabel.Text = $"{minimum} {unit}";
        section.Children.Add(slider);
        var hint = PageStyles.Hint(description);
        hint.Margin = new Thickness(0, 2, 0, 0);
        section.Children.Add(hint);
        return slider;
    }

    private static ComboBox Choice(string title, string[] choices)
    {
        var control = new ComboBox { ItemsSource = choices, MinWidth = 180, HorizontalAlignment = HorizontalAlignment.Right };
        AutomationProperties.SetName(control, title);
        return control;
    }

    private static Control StyleChoice(string label, bool glass)
    {
        var sample = new WonderThemeScope { GlassOverride = glass };
        sample.Child = new Border
        {
            Width = 28, Height = 18, CornerRadius = new CornerRadius(4),
            BorderBrush = sample.Palette.Materials.GlassRim, BorderThickness = new Thickness(1),
            Background = sample.Palette.Materials.FrostedPanel,
            Child = new Border
            {
                Margin = new Thickness(3), CornerRadius = new CornerRadius(2),
                Background = sample.Palette.Materials.GlassFace,
                BorderBrush = sample.Palette.Materials.ActiveGlassRim, BorderThickness = new Thickness(1)
            }
        };
        return new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 8,
            Children = { sample, new HoverScrollTextBlock { Text = label, VerticalAlignment = VerticalAlignment.Center } }
        };
    }

    private static Grid ChoiceRow(string title, Control choice)
    {
        var row = new Grid { ColumnDefinitions = new ColumnDefinitions("*,Auto"), Margin = new Thickness(0, 6, 0, 0) };
        var label = PageStyles.Label(title);
        label.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(label);
        Grid.SetColumn(choice, 1);
        row.Children.Add(choice);
        return row;
    }

    private static StackPanel Section(string title, string subtitle)
    {
        var stack = new StackPanel { Spacing = 8 };
        stack.Children.Add(PageStyles.SectionTitle(title));
        stack.Children.Add(PageStyles.Hint(subtitle));
        return stack;
    }

}
