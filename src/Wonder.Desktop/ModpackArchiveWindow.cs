// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Wonder.Application;
using Wonder.Core;
using Wonder.Infrastructure;
using ResourceProvider = Wonder.Core.ResourceProvider;

namespace Wonder.Desktop;

internal sealed class ModpackArchiveWindow : Window
{
    private readonly StackPanel _body = new() { Spacing = 10 };
    private readonly TextBlock _status = PageStyles.Hint();
    private readonly Button _apply = new() { IsEnabled = false };
    private readonly CancellationTokenSource _cancel = new();
    private static readonly FilePickerFileType Mrpack = new("Modrinth 整合包") { Patterns = ["*.mrpack"] };
    private bool _closed;

    private ModpackArchiveWindow(Window owner, string title)
    {
        Title = title; Width = 620; Height = 620; MinWidth = 420; MinHeight = 340;
        FontFamily = owner.FontFamily; WindowStartupLocation = WindowStartupLocation.CenterOwner;
        PageStyles.ApplyWindowTheme(this); WonderMark.ApplyIcon(this);
        _body.Children.Add(PageStyles.DialogTitle(title));
        var layout = new Grid { Margin = new Thickness(20), RowDefinitions = new("*,Auto,Auto"), RowSpacing = 10 };
        layout.Children.Add(new ScrollViewer { Content = _body });
        AutomationProperties.SetName(_status, "整合包操作状态");
        Grid.SetRow(_status, 1); layout.Children.Add(_status);
        var close = PageStyles.Button("关闭", "关闭整合包窗口", Close);
        close.IsCancel = true;
        var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { close, _apply } };
        Grid.SetRow(actions, 2); layout.Children.Add(actions);
        Content = layout;
        Closed += (_, _) => { _closed = true; _cancel.Cancel(); };
    }

    private TextBox Input(string label, string value)
    {
        var field = new TextBox { Text = value };
        AutomationProperties.SetName(field, label); _body.Children.Add(PageStyles.Field(label, field));
        return field;
    }

    private ListBox Choices(string label, string[] files)
    {
        var list = new ListBox { ItemsSource = files, SelectionMode = SelectionMode.Multiple | SelectionMode.Toggle, MaxHeight = 180 };
        AutomationProperties.SetName(list, label);
        _body.Children.Add(PageStyles.Field(label, list));
        return list;
    }

    private void Action(string label, Func<CancellationToken, Task<bool>> apply)
    {
        _apply.Content = label;
        AutomationProperties.SetName(_apply, label);
        _apply.IsEnabled = true;
        _apply.Click += async (_, _) =>
        {
            _apply.IsEnabled = false;
            try { if (await apply(_cancel.Token) && !_closed) Close(); }
            catch (OperationCanceledException) when (_closed) { }
            catch (Exception ex) { if (!_closed) _status.Text = ex.Message; }
            finally { if (!_closed) _apply.IsEnabled = true; }
        };
    }

    internal static async Task ImportAsync(Window owner, InstanceService instances, DownloadService downloads, GameInstance? updateInstance = null)
    {
        using var file = (await owner.StorageProvider.OpenFilePickerAsync(new() { Title = "选择本地整合包",
            FileTypeFilter = [Mrpack, new("CurseForge 整合包") { Patterns = ["*.zip"] }] })).FirstOrDefault();
        if (file?.TryGetLocalPath() is not { } path || !owner.IsVisible) return;
        await ShowImportAsync(owner, instances, downloads, path, updateInstance);
    }

    internal static async Task ShowImportAsync(Window owner, InstanceService instances, DownloadService downloads, string path, GameInstance? updateInstance = null)
    {
        var dialog = new ModpackArchiveWindow(owner, updateInstance is null ? "导入本地整合包" : "从本地整合包更新");
        dialog.Opened += async (_, _) =>
        {
            dialog._status.Text = "正在核对清单和文件指纹…";
            try
            {
                var preview = await Task.Run(() => MinecraftDownloadCatalog.InspectLocalModpackAsync(path, dialog._cancel.Token), dialog._cancel.Token);
                if (dialog._closed) return;
                dialog._body.Children.Add(PageStyles.Body($"{preview.Format} · {preview.Name} {preview.Version}\nMinecraft {preview.Minecraft} · {preview.Loader} {preview.LoaderVersion}"));
                dialog._body.Children.Add(new Expander { Header = $"查看安装清单（{preview.Downloads} 个下载项，{preview.Overrides} 个覆盖文件）",
                    Content = new ListBox { ItemsSource = preview.Contents, MaxHeight = 168 } });
                var optional = preview.OptionalFiles.Count == 0 ? null : dialog.Choices("可选内容（点击选择）", preview.OptionalFiles.ToArray());
                if (updateInstance is not null && downloads.Catalog is IResourceUpdates updates)
                {
                    dialog._body.Children.Add(PageStyles.Body("目标实例：" + updateInstance.Name + "\n" + updateInstance.EffectiveSettings.GameDirectory));
                    dialog._status.Text = "可先查看文件变更。确认应用后将保存更新回退点。";
                    dialog.Action("预览更新", async ct =>
                    {
                        var request = preview.Install(updateInstance.Name, updateInstance.RootDirectory, updateInstance.EffectiveSettings.JavaPath,
                            optional?.SelectedItems?.Cast<string>());
                        var progress = new Progress<DownloadProgress>(p => { if (!dialog._closed) dialog._status.Text = p.Stage; });
                        using var plan = await updates.PreviewLocalPackUpdateAsync(updateInstance, request, downloads.Options, progress, ct);
                        if (dialog._closed || !await ConfirmBindingAsync(dialog, plan, preview.Name, ct)) return false;
                        dialog._status.Text = "正在应用更新并保存回退点…";
                        await instances.ApplyResourceUpdateAsync(updateInstance.Id, updates, plan, ct);
                        return true;
                    });
                    return;
                }
                var name = dialog.Input("新实例名称", preview.Name);
                var parent = dialog.Input("游戏目录", instances.SelectedGameDirectory ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Games", "Wonder"));
                dialog._body.Children.Add(PageStyles.Button("选择游戏目录…", "选择整合包安装位置", async () =>
                {
                    using var folder = (await dialog.StorageProvider.OpenFolderPickerAsync(new() { Title = "选择游戏目录" })).FirstOrDefault();
                    if (folder?.TryGetLocalPath() is { } selected) parent.Text = selected;
                }));
                var target = PageStyles.Hint();
                void UpdatePath() => target.Text = string.IsNullOrWhiteSpace(parent.Text) || string.IsNullOrWhiteSpace(name.Text) ? "" :
                    "安装位置：" + Path.Combine(parent.Text.Trim(), "instances", name.Text.Trim());
                name.TextChanged += (_, _) => UpdatePath(); parent.TextChanged += (_, _) => UpdatePath();
                UpdatePath(); dialog._body.Children.Add(target);
                dialog._status.Text = preview.Format == ResourceProvider.CurseForge && preview.Downloads != 0 ?
                    "下载清单中的 CurseForge 资源需要已配置 API Key。安装进度见下载中心。" : "确认后加入下载中心，安装完成后登记为新实例。";
                dialog.Action("确认导入", _ =>
                {
                    var destination = DownloadCenterWindow.NewGameInstallPath(parent.Text, name.Text);
                    downloads.QueueResource(preview.Install(name.Text!.Trim(), destination, instances.Catalog.GlobalSettings.JavaPath, optional?.SelectedItems?.Cast<string>()));
                    return Task.FromResult(true);
                });
            }
            catch (OperationCanceledException) when (dialog._closed) { }
            catch (Exception ex) { if (!dialog._closed) dialog._status.Text = ex.Message; }
        };
        try { await dialog.ShowDialog(owner); } finally { dialog._cancel.Dispose(); }
    }

    internal static async Task<bool> ConfirmBindingAsync(Window owner, ResourceUpdatePlan plan, string newPackName, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var dialog = new Window { Title = "确认本地整合包更新", Width = 620, Height = 500, MinWidth = 400, MinHeight = 310,
            FontFamily = owner.FontFamily, WindowStartupLocation = WindowStartupLocation.CenterOwner };
        PageStyles.ApplyWindowTheme(dialog); WonderMark.ApplyIcon(dialog);
        var details = new StackPanel { Spacing = 10 };
        details.Children.Add(PageStyles.DialogTitle("核对本地整合包来源"));
        details.Children.Add(PageStyles.Body($"当前包：{plan.PreviousPackName} · {plan.OldVersion}\n新归档：{newPackName} · {plan.NewVersion}"));
        details.Children.Add(PageStyles.Hint(plan.CanApply ? "本地归档无法通过平台证明属于同一项目。请核对两个包的名称、版本及下方变更。" : "存在冲突，请先处理列出的文件后重新预览。"));
        var list = new ListBox { ItemsSource = plan.Changes.Select(change => change.Action + "  " + change.Path).ToArray(), MinHeight = 80 };
        AutomationProperties.SetName(list, "本地整合包更新变更");
        var reviewed = new CheckBox { Content = "我已核对两个包，确认将新归档作为当前整合包的更新", IsEnabled = plan.CanApply };
        AutomationProperties.SetName(reviewed, "核对并绑定新归档");
        var apply = PageStyles.Button("应用更新", "应用本地整合包更新", () => dialog.Close(true));
        apply.IsEnabled = false;
        reviewed.IsCheckedChanged += (_, _) => apply.IsEnabled = plan.CanApply && reviewed.IsChecked == true;
        var dismiss = PageStyles.Button("返回", "返回本地整合包预览", () => dialog.Close(false)); dismiss.IsCancel = true;
        var buttons = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Children = { dismiss, apply } };
        var layout = new Grid { Margin = new Thickness(20), RowDefinitions = new("Auto,*,Auto,Auto"), RowSpacing = 12 };
        layout.Children.Add(details); Grid.SetRow(list, 1); layout.Children.Add(list); Grid.SetRow(reviewed, 2); layout.Children.Add(reviewed);
        Grid.SetRow(buttons, 3); layout.Children.Add(buttons); dialog.Content = layout;
        using var registration = ct.Register(() => Dispatcher.UIThread.Post(() => { if (dialog.IsVisible) dialog.Close(false); }));
        var decision = await dialog.ShowDialog<bool>(owner);
        ct.ThrowIfCancellationRequested();
        return decision;
    }

    internal static Task ExportAsync(Window owner, MinecraftDownloadCatalog catalog, DownloadOptions options, GameInstance instance) =>
        new ModpackExportWindow(catalog, options, instance) { FontFamily = owner.FontFamily }.ShowDialog(owner);
}
