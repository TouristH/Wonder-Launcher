// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia.Controls;
using Wonder.Core;
using Wonder.Extensibility.Contracts;
using Wonder.Workspace;

namespace Wonder.Desktop;

public sealed partial class MainWindow
{
    private PluginGuideWindow? _pluginGuideWindow;
    private PluginGuideContribution? _pluginGuide;
    private readonly HashSet<PluginGuideRegistration> _finishedGuides = new(ReferenceEqualityComparer.Instance);

    private void SynchronizePluginGuides()
    {
        var contributions = _plugins.Guides;
        if (_pluginGuide is { } current && !contributions.Any(item =>
                item.PluginId == current.PluginId && ReferenceEquals(item.Guide, current.Guide)))
            WithdrawPluginGuide();
        _finishedGuides.RemoveWhere(guide => !contributions.Any(item => ReferenceEquals(item.Guide, guide)));
    }

    internal void OpenPluginGuide(string pluginId)
    {
        SynchronizePluginGuides();
        if (!IsVisible || _workspaceStorageClosed || _deferPluginComponents ||
            _startupLogoActive || _startupPlayback is not null) return;
        var contribution = _plugins.Guides.FirstOrDefault(item => item.PluginId == pluginId);
        if (contribution is null) return;
        _pluginManagerWindow?.Close();
        if (_pluginGuideWindow is not null)
        {
            if (ReferenceEquals(_pluginGuide?.Guide, contribution.Guide))
            {
                _pluginGuideWindow.Activate();
                return;
            }
            WithdrawPluginGuide();
        }
        _pluginGuide = contribution;
        var guide = _finishedGuides.Contains(contribution.Guide)
            ? contribution.Guide with { StartStep = 0 }
            : contribution.Guide;
        var window = new PluginGuideWindow(guide,
            target => NavigatePluginGuide(contribution.PluginId, target), result => CompletePluginGuide(contribution, result))
        { FontFamily = FontFamily };
        _pluginGuideWindow = window;
        window.Show(this);
    }

    private void CompletePluginGuide(PluginGuideContribution contribution, PluginGuideResult result)
    {
        if (_pluginGuide is null || !ReferenceEquals(_pluginGuide.Guide, contribution.Guide)) return;
        if (result == PluginGuideResult.Completed && contribution.Guide.CompletionTarget != PluginGuideTarget.None)
            NavigatePluginGuide(contribution.PluginId, contribution.Guide.CompletionTarget);
        // Keep the window and its current generation alive if persistence fails.
        contribution.Guide.Complete(result);
        _finishedGuides.Add(contribution.Guide);
        _pluginGuideWindow = null; _pluginGuide = null;
    }

    private void WithdrawPluginGuide()
    {
        var window = _pluginGuideWindow;
        _pluginGuideWindow = null; _pluginGuide = null;
        window?.Withdraw();
    }

    internal string NavigatePluginGuide(string pluginId, PluginGuideTarget target)
    {
        switch (target)
        {
            case PluginGuideTarget.Instances:
                OpenInstanceManager();
                _instanceManager!.ShowInstanceList();
                return _instances.Catalog.Instances.Count == 0
                    ? "实例列表已打开。可以先导入已有实例，也可以继续了解其他功能。"
                    : "实例列表已打开。点击实例可切换目标；看完后回到这里继续。";
            case PluginGuideTarget.InstanceMemory:
                if (_instances.SelectedInstance is { } instance)
                {
                    OpenInstanceManager();
                    _instanceManager!.ShowMemorySettings(instance.Id);
                    return "已打开所选实例的 Java 与内存设置。修改后需在该窗口保存；看完后继续。";
                }
                OpenSettings();
                _settingsWindow!.ShowGameMemorySettings();
                return "尚未选择实例，已打开全局 Java 与内存设置。可以先了解，也可以稍后导入实例。";
            case PluginGuideTarget.InstanceLaunch:
            case PluginGuideTarget.InstanceOverview:
                _workspace.EnsureInstanceOverview(target == PluginGuideTarget.InstanceLaunch ? ComponentIds.Launch : ComponentIds.Instances);
                Activate();
                return _instances.SelectedInstance is null
                    ? "实例管理、启动和日志入口已在工作区显示。选择实例后即可使用启动按钮；现在可以继续。"
                    : "实例管理、启动和日志入口已在工作区显示。是否启动由你决定，看完后继续。";
            case PluginGuideTarget.InstanceLaunchLog:
                _workspace.EnsureInstanceOverview(ComponentIds.LaunchLog);
                Activate();
                return "已定位到启动日志。启动后可在这里查看输出和错误；还未启动时，日志可以为空。";
            case PluginGuideTarget.PluginConfiguration:
                OpenPluginManager();
                if (!_pluginManagerWindow!.OpenConfiguration(pluginId))
                    throw new InvalidOperationException("当前插件配置暂时无法打开。");
                return "已打开这个插件的配置。保存后会应用新配置，引导会从已记录的位置继续。";
            default:
                return "";
        }
    }
}
