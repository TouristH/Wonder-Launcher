// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using System.Runtime.CompilerServices;
using Wonder.Extensibility.Contracts;

namespace Wonder.Desktop.Components;

internal sealed class PluginBoardWindow : Window
{
    internal PluginBoardWindow(PluginBoardRegistration board)
    {
        Title = board.Title;
        Width = 940; Height = 735; MinWidth = 500; MinHeight = 380;
        Background = Palette.Background; Foreground = Palette.Text;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        ShowInTaskbar = false;
        WonderMark.ApplyIcon(this);
        var view = new PluginBoardView(board);
        Content = view;
        view.Dismissed += Close;
        Opened += (_, _) => view.Open();
        Closed += (_, _) => view.Dispose();
    }
}

internal sealed class PluginBoardView : UserControl, IDisposable
{
    internal static readonly AttachedProperty<bool> HostVisibleProperty =
        AvaloniaProperty.RegisterAttached<PluginBoardView, Control, bool>("HostVisible", true, inherits: true);
    private readonly PluginBoardRegistration _board;
    private readonly StackPanel _surface = new() { Spacing = 12, Margin = new Thickness(22, 8) };
    private readonly TextBlock _caption = Text("", 15);
    private readonly TextBlock _feedback = Text("", 13);
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(50) };
    private readonly Button _pause = new() { Content = "暂停" };
    private static readonly ConditionalWeakTable<object, TransferState> Transfers = new();
    private readonly TransferState _transfer;
    private (PluginBoardAction Action, Point Point, PointerPressedEventArgs Press)? _drag;
    private string? _escapeAction;
    private bool _opened;
    private bool _disposed;
    private bool _presented;
    private bool _inViewport;
    private Visual[] _owners = [];
    private PluginBoardFrame? _frame;
    private PluginBoardSpaceView? _space;
    private PluginBoardView? _companion;
    private bool _returnToSpace;
    private readonly DockPanel _layout = new();
    private readonly ScrollViewer _planar;
    private readonly Grid _body = new();
    private readonly PluginBoardViewportState _viewportState;
    public event Action? Dismissed;

    internal PluginBoardView(PluginBoardRegistration board, PluginBoardViewportState? viewportState = null)
    {
        _board = board;
        _transfer = board.TransferScope is { } scope ? Transfers.GetOrCreateValue(scope) : new();
        _pause.Content = board.GetCaption is null ? "收起" : "暂停";
        _viewportState = viewportState ?? new();
        _caption.MinHeight = 23;
        _caption.VerticalAlignment = VerticalAlignment.Center;
        AutomationProperties.SetName(_caption, "解说条");
        AutomationProperties.SetLiveSetting(_feedback, AutomationLiveSetting.Polite);
        var header = new Grid { ColumnDefinitions = new("Auto,*,Auto"), Margin = new Thickness(12, 6), ColumnSpacing = 8 };
        header.Children.Add(board.IsDocumentFolder ? PluginDocumentFolder.Header(board.Title) : Text(board.Title, 12));
        Grid.SetColumn(_caption, 1);
        header.Children.Add(_caption);
        _pause.Click += (_, _) => Pause();
        Grid.SetColumn(_pause, 2);
        header.Children.Add(_pause);
        DockPanel.SetDock(header, Dock.Top);
        _layout.Children.Add(header);
        if (board.Companions.Count > 0)
        {
            var tools = new WrapPanel { Margin = new Thickness(12, 0, 0, 4) };
            foreach (var companion in board.Companions)
            {
                var tool = new Button { Content = companion.IsDocumentFolder ? PluginDocumentFolder.Header(companion.Title) : companion.Title, Margin = new Thickness(0, 0, 6, 0) };
                AutomationProperties.SetName(tool, companion.Title);
                tool.Click += (_, _) => ShowCompanion(companion);
                tools.Children.Add(tool);
            }
            DockPanel.SetDock(tools, Dock.Top);
            _layout.Children.Add(tools);
        }
        _feedback.Margin = new Thickness(12, 5);
        _feedback.Foreground = Brush.Parse("#E0A458");
        DockPanel.SetDock(_feedback, Dock.Bottom);
        _layout.Children.Add(_feedback);
        _planar = new ScrollViewer { Content = _surface };
        _body.Children.Add(_planar);
        _layout.Children.Add(_body);
        Content = _layout;

        KeyDown += (_, args) =>
        {
            if (args.Key != Key.Escape) return;
            if (_escapeAction is { } skip) Invoke(skip, null); else Pause();
            args.Handled = true;
        };
        _timer.Tick += (_, _) => Run(() =>
        {
            if (!_presented) return;
            _board.ObserveActivity?.Invoke(TopLevel.GetTopLevel(this) is Window { IsActive: true } &&
                (IsKeyboardFocusWithin || _space is { IsVisible: true, HasViewportFocus: true }),
                _space is { IsVisible: true } && _space.ConsumeMovement());
            if (_board.Read?.Invoke() is { } frame && !ReferenceEquals(frame, _frame)) Render(frame, null, false);
            ShowRequestedCompanion();
            if (_board.GetCaption?.Invoke() is not { } caption) return;
            _caption.Text = caption.Text;
            _caption.Opacity = double.IsFinite(caption.Opacity) ? Math.Clamp(caption.Opacity, 0, 1) : 0;
        });
        AttachedToVisualTree += (_, _) =>
        {
            if (_disposed) return;
            _owners = this.GetVisualAncestors().Prepend(this).ToArray();
            foreach (var owner in _owners) owner.PropertyChanged += VisibilityChanged;
            UpdatePresentation();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            UnsubscribeVisibility();
            _inViewport = false;
            UpdatePresentation();
        };
        EffectiveViewportChanged += (_, args) =>
        {
            _inViewport = args.EffectiveViewport.Intersects(new Rect(Bounds.Size));
            UpdatePresentation();
        };
        AddHandler(PointerReleasedEvent, (_, _) => _drag = null, RoutingStrategies.Tunnel);
        AddHandler(PointerMovedEvent, StartDrag, RoutingStrategies.Tunnel);
    }

    private void UnsubscribeVisibility()
    {
        foreach (var owner in _owners) owner.PropertyChanged -= VisibilityChanged;
        _owners = [];
    }

    private void VisibilityChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == IsVisibleProperty || args.Property == Window.WindowStateProperty ||
            (ReferenceEquals(sender, this) && args.Property == HostVisibleProperty))
            UpdatePresentation();
    }

    private void UpdatePresentation()
    {
        var visible = _opened && _inViewport && GetValue(HostVisibleProperty) && _owners.Length > 0 &&
            _owners.All(owner => owner.IsVisible) && TopLevel.GetTopLevel(this) is not Window { WindowState: WindowState.Minimized };
        if (_presented == visible) return;
        _presented = visible;
        UpdateSpaceVisibility();
        if (visible)
        {
            if (_board.GetCaption is not null || _board.Read is not null || _board.ObserveActivity is not null ||
                _board.Companions.Any(item => item.TakeOpenRequest is not null)) _timer.Start();
        }
        else
        {
            _timer.Stop();
            _drag = null;
            Run(() => _board.ObserveActivity?.Invoke(false, false));
        }
    }

    private void UpdateSpaceVisibility() => _space?.SetPresentationVisible(_presented && _space.IsVisible);

    private void Pause()
    {
        if (_companion is not null) { CloseCompanion(); return; }
        if (_frame?.Groups.SelectMany(group => group.Actions).Any(action => action is { Id: "pause", Enabled: true }) == true)
            Invoke("pause", null, true);
        else Dismissed?.Invoke();
    }

    internal void Open() => Run(() =>
    {
        if (_opened || _disposed) return;
        var frame = _board.Open();
        _opened = true;
        Render(frame, null);
        if (_viewportState.InSpace && frame.Space is { } space && PluginBoardSpaceView.Available) ShowSpace(space);
        UpdatePresentation();
    });

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        UnsubscribeVisibility();
        if (!_opened) return;
        _opened = false;
        UpdatePresentation();
        _space?.Dispose();
        _companion?.Dispose();
        if (_transfer.Source == this) _transfer.Clear();
        Run(() => _board.Close?.Invoke());
    }

    private void Run(Action work)
    {
        try { work(); }
        catch (Exception error) { _feedback.Text = "工作台操作未完成：" + error.Message; }
    }

    private void Render(PluginBoardFrame frame, string? focusId, bool focus = true)
    {
        var previous = _frame;
        var preserveDrafts = !focus && previous?.Scene == frame.Scene;
        var drafts = preserveDrafts ? _surface.GetVisualDescendants().OfType<TextBox>()
            .Where(input => input.Tag is string)
            .GroupBy(input => (string)input.Tag!).Select(group => group.First())
            .ToDictionary(input => (string)input.Tag!, input => (input.Text, input.IsFocused, input.SelectionStart, input.SelectionEnd)) : null;
        _frame = frame;
        _escapeAction = frame.EscapeActionId;
        _surface.Children.Clear();
        if (!_board.IsDocumentFolder || frame.Scene != _board.Title)
            _surface.Children.Add(new TextBlock { Text = frame.Scene, FontSize = 23, FontWeight = FontWeight.SemiBold });
        if (frame.Description.Length > 0) _surface.Children.Add(Text(frame.Description, 14));
        _feedback.Text = frame.Feedback;
        _feedback.IsVisible = frame.Feedback.Length > 0;
        if (frame.Space is { } space && PluginBoardSpaceView.Available)
        {
            var enter = new Button { Content = "进入场地" };
            enter.Click += (_, _) => ShowSpace(space);
            _surface.Children.Add(enter);
            if (previous?.Space != space) _space?.Update(space);
        }
        else if (_space?.IsVisible == true) ShowPlanar();
        var readings = new WrapPanel();
        foreach (var reading in frame.Readouts)
        {
            var tag = Text(reading.Label, 11);
            tag.Foreground = Palette.Muted;
            readings.Children.Add(new Border
            {
                Background = Palette.Raised, BorderBrush = Palette.Line,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(5),
                Padding = new Thickness(9, 5), Margin = new Thickness(0, 0, 7, 5),
                Child = new StackPanel { Children = { tag, Text(reading.Text, 13) } }
            });
        }
        if (readings.Children.Count > 0) _surface.Children.Add(readings);

        Control? first = null, focused = null;
        UniformGrid? tiles = null;
        foreach (var group in frame.Groups)
        {
            var section = new StackPanel { Spacing = 5 };
            if (group.Label.Length > 0 && (!_board.IsDocumentFolder || group.Label != frame.Scene))
                section.Children.Add(new TextBlock { Text = group.Label, FontSize = 15, FontWeight = FontWeight.SemiBold });
            if (group.Track is { } track) section.Children.Add(DrawTrack(track));
            if (group.Text.Length > 0)
                section.Children.Add(group.SelectableText
                    ? new SelectableTextBlock { Text = group.Text, FontSize = 13, TextWrapping = TextWrapping.Wrap }
                    : Text(group.Text, 13));
            var choices = new WrapPanel();
            var entry = group.InputActionId is null ? null : new TextBox
            {
                Tag = group.InputActionId, Text = group.InputValue, MaxLength = group.Multiline ? 16_384 : 256, MinWidth = 124,
                AcceptsReturn = group.Multiline, TextWrapping = group.Multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
                MinHeight = group.Multiline ? 90 : 0, MaxHeight = 230, Margin = new Thickness(0, 0, 7, 5)
            };
            if (entry is not null)
            {
                if (drafts?.TryGetValue(group.InputActionId!, out var draft) == true)
                {
                    entry.Text = draft.Text;
                    entry.SelectionStart = draft.SelectionStart;
                    entry.SelectionEnd = draft.SelectionEnd;
                    if (draft.IsFocused) focused = entry;
                }
                AutomationProperties.SetName(entry, group.InputLabel);
                entry.PlaceholderText = group.InputLabel;
                entry.KeyDown += (_, args) =>
                {
                    if (group.Multiline || args.Key != Key.Enter || !group.Actions.Any(a => a.Id == group.InputActionId && a.Enabled)) return;
                    Invoke(group.InputActionId!, entry.Text);
                    args.Handled = true;
                };
                first ??= entry;
                if (group.InputActionId == focusId) focused = entry;
                choices.Children.Add(entry);
                if (group.DraftActionId is { } draftId)
                {
                    var save = new Button { Content = "保存草稿", Margin = new Thickness(0, 0, 7, 5) };
                    save.Click += (_, _) => Invoke(draftId, entry.Text);
                    choices.Children.Add(save);
                }
            }
            foreach (var item in group.Actions)
            {
                var button = new Button
                {
                    Content = Text(item.Selected ? "✓ " + item.Label : item.Label, 13), IsEnabled = item.Enabled,
                    MaxWidth = 420, MinHeight = 34, Margin = new Thickness(0, 0, 7, 5), Padding = new Thickness(9, 5)
                };
                if (item.Selected) button.BorderBrush = Brush.Parse("#E0A458");
                AutomationProperties.SetName(button, item.Label);
                button.Click += async (_, _) =>
                {
                    if (item.ReadsTextFile) await ReadTextFile(item.Id);
                    else Invoke(item.Id, group.InputActionId == item.Id ? entry?.Text : null, item.ClosesBoard);
                };
                choices.Children.Add(ConfigureDrag(button, item));
                if (!item.Enabled) continue;
                first ??= button;
                if (focused is null && item.Id == focusId) focused = button;
            }
            section.Children.Add(choices);
            if (group.Tile)
            {
                if (tiles is null)
                {
                    tiles = new UniformGrid { Rows = 1 };
                    _surface.Children.Add(tiles);
                }
                tiles.Children.Add(new Border
                {
                    BorderBrush = Palette.Line, BorderThickness = new Thickness(1, 2, 1, 1),
                    Background = Palette.Raised, CornerRadius = new CornerRadius(5),
                    Margin = new Thickness(0, 0, 6, 1), Padding = new Thickness(10), Child = section
                });
            }
            else
            {
                tiles = null;
                _surface.Children.Add(section);
            }
        }
        if (_planar.IsVisible)
        {
            if (focus) (focused ?? first ?? _pause).Focus();
            else focused?.Focus();
        }
    }

    private void ShowRequestedCompanion()
    {
        if (!IsEffectivelyVisible) return;
        foreach (var companion in _board.Companions)
            if (companion.TakeOpenRequest?.Invoke() == true) { ShowCompanion(companion); break; }
    }

    internal void FocusPage()
    {
        if (_board.Read?.Invoke() is { } frame && !ReferenceEquals(frame, _frame)) Render(frame, null, false);
        _pause.Focus();
    }

    private void ShowCompanion(PluginBoardRegistration companion)
    {
        if (_companion is not null && ReferenceEquals(_companion._board, companion))
        {
            _companion.FocusPage();
            return;
        }
        CloseCompanion();
        if (TopLevel.GetTopLevel(this)?.GetVisualDescendants().OfType<PluginCardPresenter.EmbeddedBoardHost>()
                .FirstOrDefault(host => ReferenceEquals(host.Board, companion) &&
                    host.FindAncestorOfType<ComponentView>() is { IsInVisibleViewport: true }) is { OpenBoard: { } show })
        {
            show();
            return;
        }

        _returnToSpace = _space?.IsVisible == true;
        if (_space is not null) _space.IsVisible = false;
        UpdateSpaceVisibility();
        _planar.IsVisible = false;
        _companion = new(companion);
        _companion.Dismissed += CloseCompanion;
        _body.Children.Add(_companion);
        _companion.Open();
    }

    private void CloseCompanion()
    {
        if (_companion is null) return;
        _companion.Dispose();
        _body.Children.Remove(_companion);
        _companion = null;
        if (_returnToSpace && _space is not null) _space.IsVisible = true;
        else _planar.IsVisible = true;
        UpdateSpaceVisibility();
        _pause.Focus();
    }

    private void ShowSpace(PluginBoardSpace space)
    {
        if (_space is null)
        {
            _space = new PluginBoardSpaceView(ShowPlanar, Inspect, _viewportState);
            _body.Children.Add(_space);
        }
        _space.Update(space);
        _space.IsVisible = true;
        UpdateSpaceVisibility();
        _planar.IsVisible = false;
        _viewportState.InSpace = true;
    }

    private void ShowPlanar()
    {
        if (_space is not null) _space.IsVisible = false;
        UpdateSpaceVisibility();
        _planar.IsVisible = true;
        _viewportState.InSpace = false;
        _pause.Focus();
    }

    private void Inspect(string id, bool crossed)
    {
        if (_frame?.Groups.SelectMany(group => group.Actions).FirstOrDefault(action => action.Id == id) is not { Enabled: true } action) return;
        if (_frame.Groups.Any(group => group.InputActionId == id))
        {
            ShowPlanar();
            Render(_frame, id);
        }
        else Invoke(id, crossed ? "space" : null, action.ClosesBoard);
    }

    private void Invoke(string id, string? value, bool closes = false) => Run(() =>
    {
        var frame = _board.Invoke(id, value);
        if (closes && string.IsNullOrEmpty(frame.Feedback)) { Dismissed?.Invoke(); return; }
        Render(frame, id);
        ShowRequestedCompanion();
    });

    private async Task ReadTextFile(string action)
    {
        if (TopLevel.GetTopLevel(this)?.StorageProvider is not { CanOpen: true } storage) return;
        try
        {
            var files = await storage.OpenFilePickerAsync(new()
            {
                Title = "选择日志文件", AllowMultiple = false,
                FileTypeFilter = [new("文本日志") { Patterns = ["*.log", "*.txt"] }, FilePickerFileTypes.All]
            });
            if (!_opened || files.Count == 0) return;
            using var file = files[0];
            await using var stream = await file.OpenReadAsync();
            using var reader = new StreamReader(stream);
            var buffer = new char[16_384];
            var length = await reader.ReadBlockAsync(buffer);
            if (_opened) Invoke(action, new string(buffer, 0, length));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _feedback.Text = "无法读取日志文件：" + error.Message;
            _feedback.IsVisible = true;
        }
    }

    private Control ConfigureDrag(Button button, PluginBoardAction item)
    {
        if (item.DragGroup is not null)
            button.AddHandler(PointerPressedEvent, (_, press) =>
            {
                if (press.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
                    _drag = (item, press.GetPosition(this), press);
            }, RoutingStrategies.Tunnel);
        if (item.DropGroup is null) return button;
        // The slot still accepts a drop when its click action needs a source selection.
        var slot = new Border { Background = Brushes.Transparent, Child = button };
        DragDrop.SetAllowDrop(slot, true);
        DragDrop.AddDragOverHandler(slot, (_, args) =>
        {
            args.DragEffects = _transfer.Action?.DragGroup == item.DropGroup ? DragDropEffects.Move : DragDropEffects.None;
            args.Handled = true;
        });
        DragDrop.AddDropHandler(slot, (_, args) =>
        {
            if (_transfer.Action is not { } source || _transfer.Source is not { } origin) return;
            Run(() =>
            {
                if (!TransferFrom(origin, source.Id, item.Id)) return;
                args.Handled = true;
                args.DragEffects = DragDropEffects.Move;
            });
        });
        return slot;
    }

    private async void StartDrag(object? sender, PointerEventArgs args)
    {
        if (_drag is not { } pending || !args.GetCurrentPoint(this).Properties.IsLeftButtonPressed) return;
        var distance = args.GetPosition(this) - pending.Point;
        if (Math.Abs(distance.X) < 6 && Math.Abs(distance.Y) < 6) return;
        _drag = null;
        args.Handled = true;
        _transfer.Source = this;
        _transfer.Action = pending.Action;
        try
        {
            var data = new DataTransfer();
            data.Add(DataTransferItem.CreateText("Wonder plugin board"));
            await DragDrop.DoDragDropAsync(pending.Press, data, DragDropEffects.Move);
        }
        catch (Exception error) { _feedback.Text = "拖放未完成：" + error.Message; }
        finally { _transfer.Clear(); }
    }

    internal bool TransferFrom(PluginBoardView origin, string sourceId, string targetId)
    {
        if (!_opened || !origin._opened || !ReferenceEquals(_transfer, origin._transfer)) return false;
        if (origin.FindAction(sourceId) is not { Enabled: true, DragGroup: { } group } ||
            FindAction(targetId)?.DropGroup != group) return false;
        origin._board.Invoke(sourceId, null);
        Render(_board.Invoke(targetId, null), targetId);
        return true;
    }

    private PluginBoardAction? FindAction(string id) => (_board.Read?.Invoke() ?? _frame)?.Groups
        .SelectMany(group => group.Actions).FirstOrDefault(action => action.Id == id);

    private sealed class TransferState
    {
        public PluginBoardView? Source { get; set; }
        public PluginBoardAction? Action { get; set; }
        public void Clear() { Source = null; Action = null; }
    }

    private static TextBlock Text(string value, double size) => new()
    {
        Text = value, FontSize = size, TextWrapping = TextWrapping.Wrap
    };

    private static Control DrawTrack(PluginBoardTrack track)
    {
        var exit = Math.Clamp(track.ExitLane, 0, 2);
        var x = 54 + exit * 46;
        var rail = Geometry.Parse(FormattableString.Invariant($"M 100,6 L 100,17 L {x},36 L {x},52"));
        var metal = Brush.Parse(track.Arrived ? "#E0A458" : "#7F929C");
        var ties = new Canvas { Width = 200, Height = 58, IsHitTestVisible = false };
        foreach (var point in new[] { new Point(100, 7), new Point(100, 16), new Point(x, 39), new Point(x, 48) })
        {
            var tie = new Rectangle { Width = 22, Height = 3, Fill = Brush.Parse("#826B52") };
            Canvas.SetLeft(tie, point.X - 11); Canvas.SetTop(tie, point.Y - 1);
            ties.Children.Add(tie);
        }
        ties.Children.Add(new Avalonia.Controls.Shapes.Path { Data = rail, Stroke = metal, StrokeThickness = 11 });
        ties.Children.Add(new Avalonia.Controls.Shapes.Path { Data = rail, Stroke = Palette.Background, StrokeThickness = 6 });
        for (var lane = 0; lane < 3; lane++)
        {
            var port = new Ellipse { Width = 8, Height = 8, Fill = lane == exit ? metal : Palette.Line };
            Canvas.SetLeft(port, 50 + lane * 46); Canvas.SetTop(port, 49);
            ties.Children.Add(port);
        }
        if (track.HasTicket)
        {
            var ticket = new Rectangle { Width = 22, Height = 12, RadiusX = 2, RadiusY = 2, Fill = Brush.Parse("#EAC57B") };
            Canvas.SetLeft(ticket, (track.Arrived ? x : 100) - 11); Canvas.SetTop(ticket, track.Arrived ? 41 : 8);
            ties.Children.Add(ticket);
        }
        return new Viewbox { Height = 57, Stretch = Stretch.Uniform, Child = ties };
    }
}
