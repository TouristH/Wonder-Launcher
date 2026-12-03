// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Text.Json.Serialization;
using Wonder.Core;
using Wonder.UI;

namespace Wonder.Workspace;

public enum LauncherTheme { System, Dark, Light }
public enum InterfaceStyle { FrostedGlass, Flat }
public enum AccentColor { Mint, Blue, Amber, Rose }
public enum InstanceLayout { Grid, List }
public enum StartupLogoAnimation { SettledTwinkle = 0, FragmentRelease = 1 }

public sealed record LauncherSettings
{
    public const int MinimumHoldDelayMilliseconds = 40;
    public const int DefaultHoldDelayMilliseconds = 150;
    public const int MaximumHoldDelayMilliseconds = 250;

    [JsonRequired] public int Version { get; init; } = 1;
    [JsonRequired] public LauncherTheme Theme { get; init; } = LauncherTheme.Dark;
    public InterfaceStyle InterfaceStyle { get; init; } = InterfaceStyle.FrostedGlass;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public MotionMode MotionMode { get; init; } = MotionMode.Standard;
    public int MotionSpeedPercent { get; init; } = MotionPolicy.DefaultSpeedPercent;
    [JsonRequired] public AccentColor Accent { get; init; } = AccentColor.Mint;
    public bool ShowDailyStartupLogo { get; init; } = true;
    public StartupLogoAnimation StartupLogoAnimation { get; init; } = StartupLogoAnimation.SettledTwinkle;
    public DateOnly? LastStartupLogoDate { get; init; }
    [JsonRequired] public int WorkspacePadding { get; init; } = 22;
    public int ComponentScalePercent { get; init; } = 100;
    public bool ShowAreaNumbers { get; init; }
    public bool SnapComponentsToGrid { get; init; }
    public InstanceLayout InstanceLayout { get; init; } = InstanceLayout.Grid;
    public DownloadSource DownloadSource { get; init; } = DownloadSource.Automatic;
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public ResourceProvider DefaultResourceProvider { get; init; } = ResourceProvider.Modrinth;
    public int ConcurrentDownloads { get; init; } = 8;
    public int DownloadConnections { get; init; } = 4;
    public int DownloadRetries { get; init; } = 3;
    [JsonRequired] public int HoldDelayMilliseconds { get; init; } = DefaultHoldDelayMilliseconds;
    [JsonRequired] public int SidebarExtent { get; init; } = 320;
    [JsonRequired] public int SidebarCloseDelayMilliseconds { get; init; } = 280;

    public void Validate()
    {
        if (Version != 1)
            throw new InvalidDataException("设置文件版本不受支持。");
        if (!Enum.IsDefined(Theme) || !Enum.IsDefined(Accent))
            throw new InvalidDataException("设置中的主题或强调色无效。");
        if (!Enum.IsDefined(InterfaceStyle))
            throw new InvalidDataException("设置中的界面风格无效。");
        if (!Enum.IsDefined(MotionMode) || MotionSpeedPercent is < MotionPolicy.MinimumSpeedPercent or > MotionPolicy.MaximumSpeedPercent)
            throw new InvalidDataException("设置中的动效模式或动画速度无效。");
        if (!Enum.IsDefined(InstanceLayout))
            throw new InvalidDataException("实例排列方式无效。");
        if (!Enum.IsDefined(StartupLogoAnimation))
            throw new InvalidDataException("开场动画样式无效。");
        if (!Enum.IsDefined(DownloadSource) || !Enum.IsDefined(DefaultResourceProvider) || ConcurrentDownloads is < 1 or > 32 ||
            DownloadConnections is < 1 or > 16 || DownloadRetries is < 0 or > 8)
            throw new InvalidDataException("下载源或下载并发参数无效。");
        if (ComponentScalePercent is < 50 or > 200)
            throw new InvalidDataException("组件大小必须在 50% 到 200% 之间。");
        if (WorkspacePadding is < 0 or > 40 ||
            HoldDelayMilliseconds is < MinimumHoldDelayMilliseconds or > MaximumHoldDelayMilliseconds ||
            SidebarExtent is < 200 or > 600 || SidebarCloseDelayMilliseconds is < 100 or > 1000)
            throw new InvalidDataException("设置中的工作区边距、长按时间或侧边栏选项超出允许范围。");
    }
}
