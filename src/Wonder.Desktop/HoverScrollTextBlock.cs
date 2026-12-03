// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Wonder.Desktop;

internal sealed class HoverScrollTextBlock : TextBlock
{
    private const double HoverDelaySeconds = .35;
    private const double ScrollSpeed = 32;
    private InputElement? _hoverTarget;
    private TextLayout? _fullText;
    private DispatcherTimer? _timer;
    private double _hoverStarted;
    private IDisposable? _overflowTip;
    private double _overflow, _offset;

    internal InputElement? HoverTarget { get; init; }

    public HoverScrollTextBlock()
    {
        MaxLines = 1;
        TextWrapping = TextWrapping.NoWrap;
        TextTrimming = TextTrimming.CharacterEllipsis;
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _hoverTarget = HoverTarget ?? this.FindAncestorOfType<ComboBoxItem>();
        if (_hoverTarget is null) return;
        _hoverTarget.PointerEntered += OnPointerEntered;
        _hoverTarget.PointerExited += OnPointerExited;
        StartScroll(Bounds.Width);
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        if (_hoverTarget is not null)
        {
            _hoverTarget.PointerEntered -= OnPointerEntered;
            _hoverTarget.PointerExited -= OnPointerExited;
            _hoverTarget = null;
        }
        ResetScroll();
        base.OnDetachedFromVisualTree(e);
    }

    protected override void OnMeasureInvalidated()
    {
        ResetScroll();
        base.OnMeasureInvalidated();
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var size = base.ArrangeOverride(finalSize);
        if (size.Width != Bounds.Width) ResetScroll();
        StartScroll(size.Width);
        return size;
    }

    protected override void RenderTextLayout(DrawingContext context, Point origin)
    {
        if (_fullText is null || _offset == 0)
        {
            base.RenderTextLayout(context, origin);
            return;
        }

        using var clip = context.PushClip(new Rect(Bounds.Size).Deflate(Padding));
        var shift = FlowDirection == FlowDirection.RightToLeft ? _offset - _overflow : -_offset;
        _fullText.Draw(context, new Point(origin.X + shift, origin.Y));
    }

    private void OnPointerEntered(object? sender, PointerEventArgs e) => StartScroll(Bounds.Width);

    private void OnPointerExited(object? sender, PointerEventArgs e) => ResetScroll();

    private void StartScroll(double viewportWidth)
    {
        if (_fullText is not null || _hoverTarget?.IsPointerOver != true || !IsEffectivelyVisible || string.IsNullOrEmpty(Text)) return;
        var width = viewportWidth - Padding.Left - Padding.Right;
        if (width <= 0) return;

        var layout = new TextLayout(Text, new Typeface(FontFamily, FontStyle, FontWeight, FontStretch), FontSize, Foreground,
            textDecorations: TextDecorations, flowDirection: FlowDirection, lineHeight: LineHeight,
            letterSpacing: LetterSpacing, maxLines: 1, fontFeatures: FontFeatures);
        _overflow = layout.Width - width;
        if (_overflow <= .5)
        {
            layout.Dispose();
            return;
        }

        _fullText = layout;
        WonderMotion.Changed += UpdatePlayback;
        UpdatePlayback();
    }

    private void UpdatePlayback()
    {
        if (!WonderMotion.DecorationsEnabled)
        {
            _timer?.Stop();
            _offset = 0;
            if (ToolTip.GetTip(this) is null)
                _overflowTip = SetValue(ToolTip.TipProperty, Text, BindingPriority.StyleTrigger);
            InvalidateVisual();
            return;
        }

        _overflowTip?.Dispose();
        _overflowTip = null;
        if (_timer?.IsEnabled == true || _offset >= _overflow) return;
        if (_timer is null)
        {
            _timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
            _timer.Tick += (_, _) => AdvanceScroll();
        }
        _hoverStarted = WonderMotion.Now;
        _timer.Start();
    }

    private void AdvanceScroll()
    {
        if (!IsEffectivelyVisible)
        {
            ResetScroll();
            return;
        }

        var elapsed = (WonderMotion.Now - _hoverStarted) / 1000 - HoverDelaySeconds;
        if (elapsed <= 0) return;
        _offset = Math.Min(elapsed * ScrollSpeed, _overflow);
        InvalidateVisual();
        if (_offset >= _overflow) _timer?.Stop();
    }

    private void ResetScroll()
    {
        if (_fullText is not null) WonderMotion.Changed -= UpdatePlayback;
        _overflowTip?.Dispose();
        _overflowTip = null;
        _timer?.Stop();
        _fullText?.Dispose();
        _fullText = null;
        if (_offset == 0) return;
        _offset = 0;
        InvalidateVisual();
    }
}
