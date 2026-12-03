// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Wonder.Application;
using Wonder.Core;

namespace Wonder.Desktop;

internal sealed partial class DownloadCenterWindow
{
    private Button _managedResources = null!;
    private bool ResourceUpdateMode => _resourceDownloadMode.SelectedIndex == 2;

    private Window UpdateWindow(string title)
    {
        var window = new Window { Title = title, Width = 680, Height = 520, MinWidth = 470, MinHeight = 320,
            FontFamily = FontFamily, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        PageStyles.ApplyWindowTheme(window);
        return window;
    }

    private async Task ShowManagedResourcesAsync()
    {
        try
        {
            var instance = SelectedResourceTarget ?? throw new InvalidOperationException("请先选择实例。");
            if (_downloads.Catalog is not IResourceUpdates publisher) return;
            var items = (await publisher.ReadInstalledAsync(instance, _lifetime.Token)).ToList();
            if (items.All(item => item.Project?.Kind == DownloadResourceKind.Mod) && _downloads.InstalledPackHistory(instance) is { LocalArchivePath: null } prior)
                items.Add(new(prior.Project, prior.Project.Title, prior.Version.VersionNumber));
            var dialog = UpdateWindow(instance.Name + " · 已安装项目");
            var list = new StackPanel { Spacing = 8, Margin = new Thickness(20) };
            if (items.Count == 0) list.Children.Add(PageStyles.Hint("没有资源安装记录。旧模组可在在线项目中选择「更新已有实例」，Wonder 会按发布文件的摘要识别版本。"));
            foreach (var item in items)
            {
                if (item.Project is null) list.Children.Add(PageStyles.Hint(item.Title + " · " + item.Version + "（本地归档，可在对应线上项目中核验来源）"));
                else list.Children.Add(ActionButton(item.Title + " · " + item.Version + " · 查看发布版本", () => dialog.Close(item.Project)));
            }
            list.Children.Add(ActionButton("还原上次更新", () => dialog.Close("rollback")));
            dialog.Content = new ScrollViewer { Content = list };
            var selected = await dialog.ShowDialog<object?>(this);
            if (selected is ResourceProject project)
            {
                SelectPage(project.Kind == DownloadResourceKind.Modpack ? 2 : 1, instance);
                await SelectProjectAsync(project);
                _resourceDownloadMode.SelectedIndex = 2;
            }
            else if (selected is "rollback") await PreviewResourceChangeAsync(true);
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ShowStatus(ex.Message, true); }
    }

    private async Task PreviewResourceChangeAsync(bool rollback)
    {
        if (SelectedResourceTarget is not { } instance || _downloads.Catalog is not IResourceUpdates publisher) return;
        var project = _selectedProject;
        var version = _selectedResourceVersion;
        if (!rollback && (project is null || version is null)) return;
        var known = _resourceFamilies.SelectMany(family => family.Groups).SelectMany(group => group.Releases).DistinctBy(release => release.Id).ToArray();
        var dialog = UpdateWindow(instance.Name + (rollback ? " · 还原预览" : " · 更新预览"));
        using var operation = CancellationTokenSource.CreateLinkedTokenSource(_lifetime.Token);
        var token = operation.Token;
        var status = PageStyles.Hint(rollback ? "正在核对上次更新的文件…" : "正在准备新版本并核对本地文件…");
        var list = new ListBox();
        var apply = ActionButton(rollback ? "确认还原" : "确认更新", () => dialog.Close(true));
        apply.IsEnabled = false;
        var cancel = ActionButton("取消", () => dialog.Close(false));
        var layout = new Grid { RowDefinitions = new RowDefinitions("Auto,*,Auto"), Margin = new Thickness(20), RowSpacing = 12 };
        layout.Children.Add(status);
        Grid.SetRow(list, 1); layout.Children.Add(list);
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, HorizontalAlignment = HorizontalAlignment.Right,
            Children = { cancel, apply } };
        Grid.SetRow(buttons, 2); layout.Children.Add(buttons);
        dialog.Content = layout;
        ResourceUpdatePlan? plan = null;
        async Task Prepare()
        {
            try
            {
                var progress = new Progress<DownloadProgress>(value => { if (!token.IsCancellationRequested && plan is null) status.Text = value.Stage; });
                plan = rollback ? await publisher.PreviewRollbackAsync(instance, token) :
                    await publisher.PreviewUpdateAsync(instance, project!, version!, known, _downloads.Options, progress, token, _downloads.InstalledPackHistory(instance));
                if (token.IsCancellationRequested) return;
                status.Text = $"{instance.Name} · {plan.OldVersion} → {plan.NewVersion} · {plan.Changes.Count} 项变更";
                if (!plan.CanApply) status.Text += "（请先处理冲突）";
                list.ItemsSource = plan.Changes.Select(change => change.Action + "  " + change.Path).ToArray();
                apply.IsEnabled = plan.CanApply;
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { }
            catch (Exception ex) { status.Text = ex.Message; }
        }
        try
        {
            var closed = dialog.ShowDialog<bool>(this);
            var preparing = Prepare();
            var accepted = await closed;
            if (!accepted) operation.Cancel();
            await preparing;
            if (accepted && plan is not null)
            {
                ShowStatus(rollback ? "正在还原版本…" : "正在应用版本变更…");
                await _instances.ApplyResourceUpdateAsync(instance.Id, publisher, plan, token);
                ShowStatus(instance.Name + " · 已" + (rollback ? "还原至 " : "更新至 ") + plan.NewVersion);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception ex) { ShowStatus(ex.Message, true); }
        finally { plan?.Dispose(); }
    }
}
