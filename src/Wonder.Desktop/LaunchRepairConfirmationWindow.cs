// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Threading;
using Wonder.Core;

namespace Wonder.Desktop;

internal sealed class LaunchRepairConfirmationWindow : Window
{
    private LaunchRepairConfirmationWindow(GameInstance instance, string reason)
    {
        Title = "启动前修复 · " + instance.Name;
        Width = 570; Height = 340; MinWidth = 380; MinHeight = 250;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        PageStyles.ApplyWindowTheme(this);
        WonderMark.ApplyIcon(this);

        var diagnosis = PageStyles.Body(reason, selectable: true);
        AutomationProperties.SetName(diagnosis, "游戏完整性校验结果");
        var details = new StackPanel { Spacing = 12 };
        details.Children.Add(PageStyles.DialogTitle("要修复「" + instance.Name + "」并继续启动吗？"));
        details.Children.Add(diagnosis);
        details.Children.Add(PageStyles.Hint("Wonder 将补齐或修复可校验的游戏文件，并在需要时安装 Java。存档、模组和游戏配置会保留。"));
        details.Children.Add(PageStyles.Hint("如果原指定的 Java 无法使用，本次启动可使用修复找到的 Java。实例会保留原有 Java 设置。"));
        var cancel = PageStyles.Button("取消启动", "取消启动", () => Close(false));
        cancel.IsCancel = true;
        var repair = PageStyles.Button("修复并继续启动", "修复并继续启动", () => Close(true));
        repair.Background = Palette.Accent; repair.Foreground = Palette.OnAccent;
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { cancel, repair } };
        var layout = new Grid { RowDefinitions = new RowDefinitions("*,Auto"), RowSpacing = 16, Margin = new Thickness(24) };
        layout.Children.Add(new ScrollViewer { Content = details, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
        Grid.SetRow(actions, 1);
        layout.Children.Add(actions);
        Content = layout;
    }

    internal static Task<bool> ConfirmAsync(Window owner, GameInstance instance, string reason, CancellationToken ct)
    {
        return Dispatcher.UIThread.CheckAccess() ? Show() : Dispatcher.UIThread.InvokeAsync(Show);

        async Task<bool> Show()
        {
            ct.ThrowIfCancellationRequested();
            if (!owner.IsVisible) return false;
            if (owner.WindowState == WindowState.Minimized) owner.WindowState = WindowState.Normal;
            var dialog = new LaunchRepairConfirmationWindow(instance, reason) { FontFamily = owner.FontFamily };
            using var registration = ct.Register(() => Dispatcher.UIThread.Post(() =>
            {
                if (dialog.IsVisible) dialog.Close(false);
            }));
            var consent = await dialog.ShowDialog<bool>(owner);
            ct.ThrowIfCancellationRequested();
            return consent;
        }
    }
}
