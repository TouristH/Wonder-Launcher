// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;

namespace Wonder.UI.Avalonia;

/// <summary>A decorative click ripple clipped to a local geometry and driven by the host clock.</summary>
public sealed class ClickRipple : Control
{
    private const uint GetClientAreaAnimation = 0x1042;
    private static readonly MotionPreset RippleMotion = new(TimeSpan.FromMilliseconds(350));
    private static readonly StyledProperty<IBrush?> AccentProperty =
        AvaloniaProperty.Register<ClickRipple, IBrush?>("RippleAccent");
    private readonly Geometry _clip;
    private readonly MotionClock _clock;
    private readonly MotionChannel _channel;
    private readonly Func<bool>? _isVisible;
    private Point _origin;
    private double _progress = 1;
    public event Action? Finished;

    static ClickRipple() => AffectsRender<ClickRipple>(AccentProperty);

    public ClickRipple(MotionClock clock, Geometry clip, Func<bool>? isVisible = null)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _channel = new MotionChannel(clock);
        _clip = clip ?? throw new ArgumentNullException(nameof(clip));
        _isVisible = isVisible;
        IsHitTestVisible = false;
        PageStyles.BindBrush(this, AccentProperty, WonderThemeResources.AccentKey);
        DetachedFromVisualTree += (_, _) => Stop();
    }

    public void Start(Point origin)
    {
        if (VisualRoot is null) return;
        if (!AnimationsEnabled(_clock))
        {
            Stop();
            return;
        }
        _origin = origin;
        _channel.Play(RippleMotion, progress =>
        {
            _progress = progress;
            InvalidateVisual();
        }, () => Finished?.Invoke(), _isVisible);
    }

    private void Stop()
    {
        if (!_channel.IsPlaying) return;
        _channel.Cancel();
        _progress = 1;
        InvalidateVisual();
        Finished?.Invoke();
    }

    public override void Render(DrawingContext context)
    {
        if (_progress >= 1 || _isVisible?.Invoke() == false) return;
        var x = Math.Max(_origin.X, Bounds.Width - _origin.X);
        var y = Math.Max(_origin.Y, Bounds.Height - _origin.Y);
        var radius = 4 + (Math.Sqrt(x * x + y * y) - 4) * (1 - Math.Pow(1 - _progress, 3));
        var accent = GetValue(AccentProperty);
        using (context.PushGeometryClip(_clip))
        using (context.PushOpacity(.18 * Math.Pow(1 - _progress, 1.5)))
            context.DrawEllipse(accent, new Pen(accent, 1.5), _origin, radius, radius);
    }

    public static bool AnimationsEnabled(MotionClock clock) => clock.Policy.Mode == MotionMode.Standard &&
        (!OperatingSystem.IsWindows() || !SystemParametersInfo(GetClientAreaAnimation, 0, out var enabled, 0) || enabled);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SystemParametersInfo(uint action, uint parameter, [MarshalAs(UnmanagedType.Bool)] out bool value, uint flags);
}
