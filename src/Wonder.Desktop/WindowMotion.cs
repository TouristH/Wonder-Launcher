// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using System.Diagnostics;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;

namespace Wonder.Desktop;

internal sealed class WindowMotion
{
    private const double DurationMilliseconds = 160;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private readonly Stopwatch _clock = new();
    private readonly ScaleTransform _scale = new();
    private readonly Control _surface;
    private IDisposable? _transform;
    private IDisposable? _inputLock;
    private readonly double _opacity;
    private double _amount = 1, _from, _to;
    private Action? _finished;

    // Animate the window's presenter. Its content can keep its own transforms and opacity.
    internal WindowMotion(Control surface)
    {
        _surface = surface;
        _opacity = surface.Opacity;
        _timer.Tick += (_, _) => Tick();
    }

    internal static bool Enabled => WonderMaterials.IsGlass &&
        Avalonia.Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime
        && ButtonClickRipples.AnimationsEnabled();

    internal void Open()
    {
        _amount = 0;
        Start(1, null);
    }

    internal void Close(Action finished)
    {
        _inputLock = TopLevel.GetTopLevel(_surface)?.SetValue(InputElement.IsEnabledProperty, false, BindingPriority.Animation);
        Start(0, finished);
    }

    private void Start(double to, Action? finished)
    {
        _from = _amount;
        _to = to;
        _finished = finished;
        if (_surface.RenderTransform is null)
            _transform = _surface.SetValue(Visual.RenderTransformProperty, _scale, BindingPriority.Animation);
        Apply();
        _clock.Restart();
        _timer.Start();
    }

    private void Tick()
    {
        var elapsed = WonderMaterials.IsGlass ? Math.Min(1, _clock.Elapsed.TotalMilliseconds / DurationMilliseconds) : 1;
        var progress = _to > _from ? 1 - Math.Pow(1 - elapsed, 3) : elapsed * elapsed;
        _amount = _from + (_to - _from) * progress;
        Apply();
        if (elapsed < 1) return;
        var finished = _finished;
        Stop();
        finished?.Invoke();
    }

    private void Apply()
    {
        _surface.SetCurrentValue(Visual.OpacityProperty, _opacity * (.45 + .55 * _amount));
        _scale.ScaleX = _scale.ScaleY = .987 + .013 * _amount;
    }

    internal void Stop()
    {
        _timer.Stop();
        _clock.Reset();
        _finished = null;
        _amount = 1;
        _surface.SetCurrentValue(Visual.OpacityProperty, _opacity);
        _transform?.Dispose();
        _transform = null;
        _inputLock?.Dispose();
        _inputLock = null;
    }
}

/// <summary>Independent tool windows. Dialog results and owner or application shutdown use Avalonia's normal close path.</summary>
internal class ToolWindow : Window
{
    private WindowMotion? _motion;
    private bool _exiting;
    private bool _finishClose;
    protected virtual bool MotionEnabled => WindowMotion.Enabled;

    protected override void OnOpened(EventArgs args)
    {
        base.OnOpened(args);
        if (MotionEnabled && Presenter is { } presenter)
        {
            _motion ??= new WindowMotion(presenter);
            _motion.Open();
        }
    }

    protected override void OnClosing(WindowClosingEventArgs args)
    {
        if (_finishClose || args.Cancel || IsDialog || !IsVisible || WindowState == WindowState.Minimized ||
            OwnedWindows.Count != 0 || args.CloseReason != WindowCloseReason.WindowClosing || Presenter is not { } presenter)
        {
            base.OnClosing(args);
            return;
        }
        if (_exiting) { args.Cancel = true; return; }
        if (!MotionEnabled) { base.OnClosing(args); return; }
        args.Cancel = true;
        _exiting = true;
        _motion ??= new WindowMotion(presenter);
        _motion.Close(() =>
        {
            _finishClose = true;
            // Raise business Closing handlers only on the actual close. A veto leaves the presenter restored.
            try { Close(); }
            finally { _finishClose = false; _exiting = false; }
        });
    }

    protected override void OnClosed(EventArgs args)
    {
        _motion?.Stop();
        base.OnClosed(args);
    }
}

public sealed partial class MainWindow
{
    private WindowMotion? _desktopMotion;
    private long? _exitSavedRevision;
    private bool _completingDesktopExit;
    private bool _skipDesktopExit;
    internal Func<bool> DesktopMotionEnabled { get; init; } = static () => WindowMotion.Enabled;

    private void PlayDesktopEntrance(object? sender, EventArgs args)
    {
        Opened -= PlayDesktopEntrance;
        Closed += (_, _) => _desktopMotion?.Stop();
        if (!DesktopMotionEnabled() || _startupLogoActive || _startupPlayback is not null || Presenter is not { } presenter) return;
        _desktopMotion = new WindowMotion(presenter);
        _desktopMotion.Open();
    }

    private void PlayDesktopExit(WindowClosingEventArgs args)
    {
        if (_exitSavedRevision.HasValue || _skipDesktopExit || args.CloseReason != WindowCloseReason.WindowClosing ||
            !DesktopMotionEnabled() || !IsVisible || WindowState == WindowState.Minimized || OwnedWindows.Count != 0 ||
            _startupLogoActive || _startupPlayback is not null || Presenter is not { } presenter) return;
        args.Cancel = true;
        _exitSavedRevision = _workspaceRevision;
        _desktopMotion ??= new WindowMotion(presenter);
        _desktopMotion.Close(() =>
        {
            _completingDesktopExit = true;
            try { Close(); }
            finally { _completingDesktopExit = false; _exitSavedRevision = null; }
        });
    }
}
