// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Wonder.Core;

namespace Wonder.Desktop;

internal sealed class ModpackExportSelection : Grid
{
    private sealed class Node(string title, Node? parent, ModpackExportItem? file = null)
    {
        public string Title { get; } = title;
        public Node? Parent { get; } = parent;
        public ModpackExportItem? File { get; } = file;
        public List<Node> Children { get; } = [];
        public int Depth { get; } = parent is null ? -1 : parent.Depth + 1;
        public string? Runtime { get; init; }
        public bool Expanded { get; set; }
        public int Count, Selected;
        public long Bytes, SelectedBytes;
        public bool? Checked => Runtime is not null ? true : Selected == 0 ? false : Selected == Count ? true : null;
        public override string ToString() => File?.RelativePath ?? Title;
    }

    private readonly Node _root = new("", null);
    private readonly List<Node> _files = [];
    private readonly ListBox _rows = new();
    private readonly TextBlock _summary = PageStyles.Hint();
    public int SelectedCount => _root.Selected;
    public long SelectedBytes => _root.SelectedBytes;
    public IEnumerable<string> SelectedPaths() => _files.Where(node => node.Selected == 1).Select(node => node.File!.RelativePath);

    public ModpackExportSelection(GameInstance instance, IReadOnlyList<ModpackExportItem> items)
    {
        RowDefinitions = new("Auto,*"); RowSpacing = 6;
        var heading = new Grid { ColumnDefinitions = new("*,Auto"), Margin = new Thickness(0, 0, 2, 0) };
        heading.Children.Add(PageStyles.SectionTitle("导出内容"));
        AutomationProperties.SetName(_summary, "已选导出文件统计");
        SetColumn(_summary, 1); heading.Children.Add(_summary);
        Children.Add(heading);
        var game = new Node("游戏本体", _root) { Runtime = instance.VersionLabel, Expanded = true };
        _root.Children.Add(game);
        Node? mods = null;
        foreach (var category in items.GroupBy(item => item.Category).OrderBy(group => group.Key))
        {
            var parent = _root;
            if (category.Key is ModpackExportCategory.GameSettings or ModpackExportCategory.PersonalInfo) parent = game;
            if (category.Key is ModpackExportCategory.EnabledMods or ModpackExportCategory.DisabledMods or
                ModpackExportCategory.ModConfiguration or ModpackExportCategory.MapsAndWaypoints)
            {
                if (mods is null) { mods = new Node("模组", _root) { Expanded = true }; _root.Children.Add(mods); }
                parent = mods;
            }
            var section = new Node(CategoryTitle(category.Key), parent)
            {
                Expanded = category.Key is ModpackExportCategory.ResourcePacks or ModpackExportCategory.ShaderPacks
            };
            parent.Children.Add(section);
            var groups = new Dictionary<string, Node>(StringComparer.Ordinal);
            foreach (var item in category)
            {
                var container = section;
                if (item.Group is { Length: > 0 } label)
                {
                    if (!groups.TryGetValue(label, out var group))
                    {
                        group = new Node(label, section); groups.Add(label, group); section.Children.Add(group);
                    }
                    container = group;
                }
                var leaf = new Node(item.Title, container, item) { Count = 1, Bytes = item.Size,
                    Selected = item.SelectedByDefault ? 1 : 0, SelectedBytes = item.SelectedByDefault ? item.Size : 0 };
                container.Children.Add(leaf); _files.Add(leaf);
                for (var p = container; p is not null; p = p.Parent)
                {
                    p.Count++; p.Bytes += leaf.Bytes; p.Selected += leaf.Selected; p.SelectedBytes += leaf.SelectedBytes;
                }
            }
        }
        AutomationProperties.SetName(_rows, "整合包导出文件树");
        _rows.Styles.Add(new Style(selector => selector.OfType<ListBoxItem>())
        {
            Setters = { new Setter(ListBoxItem.HorizontalContentAlignmentProperty, HorizontalAlignment.Stretch),
                new Setter(ListBoxItem.PaddingProperty, new Thickness(0)), new Setter(ListBoxItem.MinHeightProperty, 30d) }
        });
        _rows.ItemTemplate = new FuncDataTemplate<Node>((_, _) => new FileRow(this), supportsRecycling: true);
        _rows.Background = Brushes.Transparent;
        var surface = PageStyles.Card(_rows, new Thickness(4));
        SetRow(surface, 1); Children.Add(surface);
        RefreshRows(); RefreshSelection();
    }

    private static string CategoryTitle(ModpackExportCategory category) => category switch
    {
        ModpackExportCategory.GameSettings => "游戏本体设置", ModpackExportCategory.PersonalInfo => "游戏本体个人信息",
        ModpackExportCategory.EnabledMods => "已启用的模组", ModpackExportCategory.DisabledMods => "已禁用的模组",
        ModpackExportCategory.ModConfiguration => "模组设置", ModpackExportCategory.MapsAndWaypoints => "已绘制的地图与路标",
        ModpackExportCategory.ResourcePacks => "资源包", ModpackExportCategory.ShaderPacks => "光影包",
        ModpackExportCategory.Screenshots => "截图", ModpackExportCategory.Servers => "多人游戏服务器列表",
        ModpackExportCategory.Worlds => "存档", _ => throw new ArgumentOutOfRangeException(nameof(category))
    };

    public void RestoreSelection(IEnumerable<string> paths)
    {
        var selected = paths.ToHashSet(StringComparer.Ordinal);
        foreach (var node in _files)
        {
            var enabled = selected.Contains(node.File!.RelativePath);
            if (enabled != (node.Selected == 1)) UpdateBranch(node, enabled);
        }
        RefreshSelection();
    }

    private void Toggle(Node node)
    {
        if (node.Runtime is not null) return;
        UpdateBranch(node, node.Selected != node.Count);
        RefreshSelection();
    }

    private static void UpdateBranch(Node node, bool selected)
    {
        var count = (selected ? node.Count : 0) - node.Selected;
        var bytes = (selected ? node.Bytes : 0) - node.SelectedBytes;
        SetChildren(node);
        for (var parent = node.Parent; parent is not null; parent = parent.Parent)
        {
            parent.Selected += count; parent.SelectedBytes += bytes;
        }
        void SetChildren(Node target)
        {
            target.Selected = selected ? target.Count : 0;
            target.SelectedBytes = selected ? target.Bytes : 0;
            foreach (var child in target.Children) SetChildren(child);
        }
    }

    private void RefreshSelection()
    {
        _summary.Text = $"已选 {_root.Selected:N0} / {_root.Count:N0} 个文件 · {Size(_root.SelectedBytes)}";
        foreach (var row in _rows.GetVisualDescendants().OfType<FileRow>()) row.Update();
    }

    private void Expand(Node node)
    {
        node.Expanded = !node.Expanded; RefreshRows();
    }

    private void RefreshRows()
    {
        var scroll = _rows.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault();
        var offset = scroll?.Offset ?? default;
        var visible = new List<Node>();
        AddVisible(_root);
        _rows.ItemsSource = visible;
        if (scroll is not null) Dispatcher.UIThread.Post(() => scroll.Offset = offset, DispatcherPriority.Loaded);
        void AddVisible(Node parent)
        {
            foreach (var child in parent.Children)
            {
                visible.Add(child);
                if (child.Expanded) AddVisible(child);
            }
        }
    }

    private static string Size(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B", < 1024L * 1024 => $"{bytes / 1024d:0.#} KiB",
        < 1024L * 1024 * 1024 => $"{bytes / (1024d * 1024):0.#} MiB", _ => $"{bytes / (1024d * 1024 * 1024):0.##} GiB"
    };

    private sealed class FileRow : Grid
    {
        private readonly Button _expand = new() { Width = 28, Height = 28, Padding = new Thickness(0),
            HorizontalContentAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent, BorderThickness = new Thickness(0) };
        private readonly CheckBox _check = new() { MinHeight = 28, VerticalContentAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Stretch };
        private readonly TextBlock _label = new() { TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center };
        private readonly TextBlock _detail = PageStyles.Hint();

        public FileRow(ModpackExportSelection tree)
        {
            ColumnDefinitions = new("28,*,Auto"); ColumnSpacing = 4; MinHeight = 30;
            _detail.VerticalAlignment = VerticalAlignment.Center; _detail.TextWrapping = TextWrapping.NoWrap;
            _check.Content = _label; Children.Add(_expand); SetColumn(_check, 1); Children.Add(_check);
            SetColumn(_detail, 2); Children.Add(_detail);
            _expand.Click += (_, _) => { if (DataContext is Node n) tree.Expand(n); };
            _check.Click += (_, _) => { if (DataContext is Node n) tree.Toggle(n); };
            DataContextChanged += (_, _) => Update();
        }

        public void Update()
        {
            if (DataContext is not Node node) return;
            var id = node.File?.RelativePath ?? node.Title;
            Margin = new Thickness(3 + node.Depth * 18, 0, 8, 0);
            _expand.IsVisible = node.Children.Count != 0;
            _expand.Content = node.Expanded ? "▾" : "▸";
            AutomationProperties.SetName(_expand, (node.Expanded ? "收起" : "展开") + node.Title);
            AutomationProperties.SetName(_check, "选择" + id);
            _check.IsChecked = node.Checked; _check.IsEnabled = node.Runtime is null;
            _label.Text = node.Runtime is null ? node.Title : $"{node.Title}（必选）";
            _label.FontWeight = node.File is null ? FontWeight.SemiBold : FontWeight.Normal;
            ToolTip.SetTip(_check, node.File?.RelativePath ?? node.Runtime ?? node.Title);
            _detail.Text = node.Runtime ?? (node.File is null ? $"{node.Selected:N0} / {node.Count:N0} · {Size(node.Bytes)}" : Size(node.Bytes));
        }
    }
}
