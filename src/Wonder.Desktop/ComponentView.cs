// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Collections.ObjectModel;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Rendering;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Wonder.Desktop.Components;
using Wonder.Extensibility.Contracts;
using Wonder.UI;
using Wonder.UI.Avalonia;
using Wonder.Workspace;

namespace Wonder.Desktop;

internal sealed class ComponentView : Viewbox, IDisposable, ICustomHitTest
{
    private static readonly MotionPreset VariantChange = new(TimeSpan.FromMilliseconds(150), MotionEasing.CubicOut);
    private readonly ComponentHost _host;
    private readonly bool _preview;
    private ComponentSession? _session;
    private ComponentContent? _content;
    private ComponentDefinition _definition;
    private ComponentOutline? _outline;
    private Geometry? _presentationOutline;
    private bool _runtimeVisible = true;
    private bool _attached;
    private bool _disposed;
    private bool _selected;
    private TextPresenter? _composingPresenter;
    private Action? _pendingVariantChange;
    private DispatcherOperation? _afterComposition;
    private enum FailureSource { None, Presentation, Runtime }
    private FailureSource _failure;
    private bool _refreshing;
    private bool _inViewport;
    private double _scale = 1;
    private bool _scaleApplied;
    private bool _sidebar;
    private double _areaWidth = double.NaN;
    private bool _revealStarted;
    private MotionChannel? _surfaceMotion;
    private Control? _animatedSurface;
    private Window? _detailsWindow;
    private readonly List<Visual> _visibilityAncestors = [];
    public ComponentItem Item { get; }
    internal ComponentItem BoundApplication { get; }
    private Size? _fillSize;
    private ComponentVariant? _builtVariant;
    private readonly bool _useDefault;
    private ComponentVariantSelection Selection => _host.Registry.ResolveVariant(Item.DefinitionId,
        _useDefault ? null : Item.RequestedVariant, _sidebar);
    public ComponentVariant EffectiveVariant => Selection.Variant;
    public bool IsSidebarButton => Selection.Entry is not null;
    public Size Footprint => _fillSize ?? MeasureVariant(_host, _definition, EffectiveVariant, _areaWidth, _scale);
    private Size NativeSize => _fillSize is { } slot
        ? EffectiveVariant == ComponentVariant.Panel ? slot : new Size(_definition.Width, _definition.Height)
        : Footprint / _scale;

    internal static Size GetFootprint(ComponentHost host, ComponentItem item, double areaWidth, double scale, bool sidebar) =>
        MeasureVariant(host, host.GetDefinition(item), host.Registry.ResolveVariant(item.DefinitionId, item.RequestedVariant, sidebar).Variant, areaWidth, scale);

    private static Size MeasureVariant(ComponentHost host, ComponentDefinition definition, ComponentVariant variant, double areaWidth, double scale)
    {
        if (host.Registry.Find(definition.Id)?.Variants.TryGetValue(variant, out var presentation) == true)
            return variant == ComponentVariant.Panel ? presentation.NaturalSize : presentation.NaturalSize * scale;
        return GetFootprint(definition, areaWidth, scale, variant == ComponentVariant.Compact);
    }

    internal static Size GetFootprint(ComponentDefinition definition, double areaWidth, double scale, bool sidebarButton)
    {
        if (sidebarButton) return new Size(120 * scale, 40 * scale);
        var width = definition.Desktop.StretchToAreaWidth && double.IsFinite(areaWidth)
            ? Math.Max(ComponentGrid.Unit, areaWidth - 2 * definition.Desktop.HorizontalMargin)
            : definition.Width * scale;
        return new Size(width, definition.Height * scale);
    }

    internal bool DeferVariantChangeDuringComposition(Action change)
    {
        if (_composingPresenter is null)
        {
            if (_content?.FocusTarget is not TextBox editor ||
                editor.FindDescendantOfType<TextPresenter>() is not { PreeditText.Length: > 0 } presenter)
                return false;
            _composingPresenter = presenter;
            presenter.PropertyChanged += PreeditChanged;
        }
        _pendingVariantChange = change;
        return true;
    }

    private void PreeditChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property != TextPresenter.PreeditTextProperty || _afterComposition is not null ||
            !string.IsNullOrEmpty(_composingPresenter?.PreeditText)) return;
        // IMEs can clear preedit before delivering the committed TextInput in the same input batch.
        _afterComposition = Dispatcher.UIThread.InvokeAsync(() =>
        {
            _afterComposition = null;
            if (!string.IsNullOrEmpty(_composingPresenter?.PreeditText)) return;
            var change = _pendingVariantChange;
            CancelDeferredVariantChange();
            change?.Invoke();
        }, DispatcherPriority.Background);
    }

    internal void CancelDeferredVariantChange()
    {
        _afterComposition?.Abort();
        _afterComposition = null;
        if (_composingPresenter is not null) _composingPresenter.PropertyChanged -= PreeditChanged;
        _composingPresenter = null;
        _pendingVariantChange = null;
    }

    public void SetAreaPresentation(bool sidebar, double areaWidth, Size? fillSize = null)
    {
        _fillSize = sidebar ? null : fillSize;
        _sidebar = sidebar;
        _areaWidth = areaWidth;
        if (_builtVariant != EffectiveVariant)
        {
            // Replace the interactive tree immediately. Only the incoming surface fades;
            // the outgoing presenter can release its input, subscriptions and resources now.
            var startOpacity = _animatedSurface?.Opacity ?? .6;
            var previous = _content?.FocusTarget;
            var restoreFocus = previous?.IsFocused == true;
            (int Start, int End)? selection = previous is TextBox editor && restoreFocus
                ? (editor.SelectionStart, editor.SelectionEnd) : null;
            BuildContent();
            if (restoreFocus && _content?.FocusTarget is { } target)
            {
                target.Focus();
                if (selection is { } range && target is TextBox newEditor)
                {
                    newEditor.SelectionStart = range.Start;
                    newEditor.SelectionEnd = range.End;
                }
            }
            if (!_preview && _failure == FailureSource.None && Child is { } surface && IsInVisibleViewport && ButtonClickRipples.AnimationsEnabled())
                AnimateSurface(surface, VariantChange, startOpacity);
        }
        UpdateSize();
    }

    public ComponentView(ComponentItem item, ComponentHost host, bool preview = false, bool livePreview = false, bool useDefault = false)
    {
        _useDefault = useDefault;
        Item = item;
        BoundApplication = item.Application;
        _host = host;
        _preview = preview;
        _definition = host.GetDefinition(item);
        if (preview)
        {
            IsHitTestVisible = false;
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.None);
        }
        Stretch = Stretch.Uniform;
        StretchDirection = StretchDirection.Both;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        ToolTip.SetTip(this, _definition.Description);
        BuildContent();
        AttachedToVisualTree += (_, _) =>
        {
            if (_disposed || _preview && !livePreview) return;
            _attached = true;
            _inViewport = _preview;
            _visibilityAncestors.AddRange(this.GetVisualAncestors().Prepend(this));
            foreach (var ancestor in _visibilityAncestors) ancestor.PropertyChanged += AncestorVisibilityChanged;
            // Layout supplies the first effective viewport; an offscreen catalogue card never starts eagerly.
            _session = _host.Attach(Item, visible: false);
            _session.Changed += RuntimeChanged;
            UpdateVisibility();
            Refresh();
        };
        DetachedFromVisualTree += (_, _) =>
        {
            CancelDeferredVariantChange();
            _attached = false;
            _inViewport = false;
            ReleaseVisibilitySubscriptions();
            DetachSession();
            FinishSurfaceMotion();
        };
        EffectiveViewportChanged += (_, args) =>
        {
            if (_preview) return;
            _inViewport = args.EffectiveViewport.Intersects(new Rect(Bounds.Size));
            UpdateVisibility();
        };
    }

    internal bool IsInVisibleViewport => _attached && _runtimeVisible && _inViewport &&
        _visibilityAncestors.All(ancestor => ancestor.IsVisible);

    private void UpdateVisibility()
    {
        var visible = IsInVisibleViewport;
        if (!visible) FinishSurfaceMotion();
        _session?.SetVisible(visible);
    }

    private void AncestorVisibilityChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == IsVisibleProperty) UpdateVisibility();
    }

    private void ReleaseVisibilitySubscriptions()
    {
        foreach (var ancestor in _visibilityAncestors) ancestor.PropertyChanged -= AncestorVisibilityChanged;
        _visibilityAncestors.Clear();
    }

    public void SetRuntimeVisible(bool visible)
    {
        _runtimeVisible = visible;
        UpdateVisibility();
    }

    public void SetScale(double factor)
    {
        if (!double.IsFinite(factor) || factor <= 0)
            throw new ArgumentOutOfRangeException(nameof(factor));
        _scale = factor;
        _scaleApplied = true;
        UpdateSize();
    }

    private void UpdateSize()
    {
        Width = Footprint.Width;
        Height = Footprint.Height;
        if (Child is not null && (Child.Width != NativeSize.Width || Child.Height != NativeSize.Height))
        {
            Child.Width = NativeSize.Width;
            Child.Height = NativeSize.Height;
            if (_presentationOutline is not null)
                _presentationOutline.Transform = new ScaleTransform(NativeSize.Width, NativeSize.Height);
        }
    }

    public void RevealOnFirstActivation()
    {
        if (_revealStarted || _preview || _disposed) return;
        _revealStarted = true;
        var options = _definition.Desktop;
        if (options.RevealDurationMilliseconds <= 0 || Child is null || !_attached || !_runtimeVisible || !IsEffectivelyVisible ||
            !ButtonClickRipples.AnimationsEnabled()) return;
        var preset = new MotionPreset(TimeSpan.FromMilliseconds(options.RevealDurationMilliseconds),
            MotionEasing.CubicOut, TimeSpan.FromMilliseconds(options.RevealDelayMilliseconds));
        AnimateSurface(Child, preset, 0, options.RevealOffsetY);
    }

    private void AnimateSurface(Control surface, MotionPreset preset, double fromOpacity, double offsetY = 0)
    {
        FinishSurfaceMotion();
        _animatedSurface = surface;
        var translation = offsetY == 0 ? null : new TranslateTransform(0, offsetY);
        if (translation is not null) surface.RenderTransform = translation;
        _surfaceMotion ??= WonderMotion.CreateChannel();
        _surfaceMotion.Play(preset, progress =>
        {
            surface.Opacity = fromOpacity + (1 - fromOpacity) * progress;
            if (translation is not null) translation.Y = offsetY * (1 - progress);
        }, FinishSurfaceMotion, () => IsInVisibleViewport);
    }

    private void FinishSurfaceMotion()
    {
        if (_animatedSurface is null) return;
        _surfaceMotion?.Cancel();
        _animatedSurface.Opacity = 1;
        _animatedSurface.RenderTransform = null;
        _animatedSurface = null;
    }

    public bool IsHitAt(Point local)
    {
        if (Child is null) return false;
        var point = this.TranslatePoint(local, Child);
        var size = NativeSize;
        if (point is not { } p || !new Rect(size).Contains(p) || size.Width <= 0 || size.Height <= 0) return false;
        return _outline?.Geometry.FillContains(new Point(p.X / size.Width, p.Y / size.Height)) ?? true;
    }

    bool ICustomHitTest.HitTest(Point point) => IsHitAt(point);

    public bool CanStartDrag(Point local)
    {
        if (_disposed || !IsHitAt(local) || Child is null) return false;
        try
        {
            var point = this.TranslatePoint(local, Child);
            return point.HasValue && (_content?.CanStartDrag(point.Value) ?? true);
        }
        catch (Exception exception)
        {
            FailPresentation(exception);
            return false;
        }
    }

    public void SetSelected(bool selected)
    {
        if (_disposed) return;
        _selected = selected;
        try { _content?.SetSelected(selected); }
        catch (Exception exception) { FailPresentation(exception); }
    }

    private void RuntimeChanged(object? sender, EventArgs args) => Refresh();

    private void Refresh()
    {
        if (_disposed || _refreshing) return;
        _refreshing = true;
        try
        {
            var runtimeFailed = _session?.Status is ComponentRunStatus.Faulted or ComponentRunStatus.Unavailable ||
                _host.Registry.Find(Item.DefinitionId) is null;
            var definition = _host.GetDefinition(Item);
            if (runtimeFailed != (_failure == FailureSource.Runtime) || definition != _definition)
            {
                _definition = definition;
                ToolTip.SetTip(this, _definition.Description);
                BuildContent();
            }
            _content?.Refresh();
        }
        catch (Exception exception)
        {
            FailPresentation(exception);
        }
        finally { _refreshing = false; }
    }

    private void BuildContent()
    {
        ReleaseContent();
        if (_scaleApplied) SetScale(_scale);
        _outline = null;
        var registration = _host.Registry.Find(Item.Application.DefinitionId);
        _builtVariant = EffectiveVariant;
        var variant = registration?.Variants.GetValueOrDefault(EffectiveVariant);
        _outline = _host.GetOutline(Item, EffectiveVariant);
        if (registration is null || _session?.Status is ComponentRunStatus.Faulted or ComponentRunStatus.Unavailable)
        {
            BuildFailure(_session?.Error ?? "尚未安装或注册：" + Item.Application.DefinitionId, FailureSource.Runtime);
            return;
        }
        try
        {
            var visualDefinition = variant is null ? _definition : _definition with { Width = variant.NaturalSize.Width, Height = variant.NaturalSize.Height };
            _presentationOutline = _outline is null ? null : WonderGeometry.AtSize(_outline.Geometry, NativeSize);
            var context = new ComponentPresentationContext(visualDefinition, _preview,
                () => _session?.Values ?? new ReadOnlyDictionary<string, string>(Item.Application.State),
                (action, value) => _session?.Invoke(action, value), _presentationOutline, OpenDetails);
            _content = Selection.Entry is { } entry ? BuildSidebarEntry(context, entry) : (variant?.Create ?? registration.CreatePresentation)(context);
            _failure = FailureSource.None;
            Child = new Grid { Width = NativeSize.Width, Height = NativeSize.Height, Children = { _content.Control },
                Clip = _outline is { ClipContent: true } ? _presentationOutline : null };
            _content.SetSelected(_selected);
            _content.Refresh();
        }
        catch (Exception exception)
        {
            FailPresentation(exception);
        }
    }

    private ComponentContent BuildSidebarEntry(ComponentPresentationContext context, ComponentSidebarEntry entry)
    {
        var title = entry.Title ?? _definition.Title;
        var button = new Button
        {
            Content = title, FontSize = 11, Padding = new Thickness(10, 3),
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Center, VerticalContentAlignment = VerticalAlignment.Center,
            Background = Palette.Active, Foreground = Palette.Text, BorderBrush = Palette.Line,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8), IsEnabled = !_preview
        };
        AutomationProperties.SetName(button, "打开" + title);
        ToolTip.SetTip(button, "打开" + title + " · 长按移动");
        button.Click += (_, _) =>
        {
            if (entry.OpenPage is not null) entry.OpenPage(TopLevel.GetTopLevel(this) as Window);
            else if (entry.ActionId is not null) context.Invoke(entry.ActionId);
            else context.OpenDetails();
        };
        return new ComponentContent(button, select: selected => button.BorderBrush = selected ? Palette.Emphasis : Palette.Line);
    }

    private void OpenDetails()
    {
        if (_detailsWindow is not null) { _detailsWindow.Activate(); return; }
        var component = new ComponentView(Item, _host, useDefault: true);
        component.SetScale(1);
        var owner = TopLevel.GetTopLevel(this) as Window;
        var details = new Window
        {
            Title = _definition.Title, Width = _definition.Width + 32, Height = _definition.Height + 32,
            MinWidth = _definition.Width + 32, MinHeight = _definition.Height + 32,
            Background = Palette.Background, Content = new Border { Padding = new Thickness(16), Child = component }
        };
        WonderMark.ApplyIcon(details);
        if (owner is not null) details.FontFamily = owner.FontFamily;
        details.Closed += (_, _) => { component.Dispose(); _detailsWindow = null; };
        _detailsWindow = details;
        if (owner is null) details.Show(); else details.Show(owner);
    }

    private void FailPresentation(Exception exception)
    {
        BuildFailure(exception.Message, FailureSource.Presentation);
    }

    private void BuildFailure(string? error, FailureSource source)
    {
        ReleaseContent();
        _failure = source;
        _outline = null;
        _presentationOutline = null;
        var panel = new StackPanel { Spacing = 9, Margin = new Thickness(14) };
        panel.Children.Add(PageStyles.SectionTitle(source == FailureSource.Presentation ? "此处组件显示失败" : "组件暂不可用", TextTone.Error));
        var identifier = PageStyles.Hint(Item.Application.DefinitionId);
        identifier.FontSize = 10;
        identifier.LineHeight = double.NaN;
        panel.Children.Add(identifier);
        var message = PageStyles.Body(error ?? "");
        message.FontSize = 11;
        message.LineHeight = double.NaN;
        message.MaxHeight = 56;
        panel.Children.Add(message);
        var retry = new Button { Content = "重试", FontSize = 11, IsEnabled = !_preview, HorizontalAlignment = HorizontalAlignment.Left };
        retry.Click += (_, _) =>
        {
            if (_disposed || _preview) return;
            if (_failure == FailureSource.Presentation) BuildContent();
            else _session?.Retry();
        };
        panel.Children.Add(retry);
        _content = ComponentContent.Card(panel, canStartDrag: point => point.Y < 40);
        Child = new Grid { Width = NativeSize.Width, Height = NativeSize.Height, Children = { _content.Control } };
        _content.SetSelected(_selected);
    }

    private void DetachSession()
    {
        if (_session is null) return;
        _session.Changed -= RuntimeChanged;
        _session.Dispose();
        _session = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _detailsWindow?.Close();
        ReleaseVisibilitySubscriptions();
        DetachSession();
        ReleaseContent();
    }

    private void ReleaseContent()
    {
        CancelDeferredVariantChange();
        FinishSurfaceMotion();
        var content = _content;
        _content = null;
        // A faulty native presenter must still release its session and leave other components usable.
        try { content?.Dispose(); }
        catch (Exception error) { Wonder.Core.LauncherDiagnostics.Warn("DisposeComponentContent", error); }
    }
}
