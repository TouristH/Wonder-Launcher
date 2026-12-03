// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia.Threading;

namespace Wonder.UI.Avalonia;

/// <summary>One replaceable transition on its owner's UI thread. Cancel releases callbacks without completing them.</summary>
public sealed class MotionChannel
{
    private readonly MotionClock _clock;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(16) };
    private MotionPreset? _preset;
    private double _start;
    private Action<double>? _frame;
    private Action? _completed;
    private Func<bool>? _enabled;
    private long _generation;
    public bool IsPlaying => _preset is not null;

    public MotionChannel(MotionClock clock)
    {
        _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        _timer.Tick += (_, _) => Advance();
    }

    public void Play(MotionPreset preset, Action<double> frame, Action? completed = null, Func<bool>? enabled = null)
    {
        ArgumentNullException.ThrowIfNull(preset);
        ArgumentNullException.ThrowIfNull(frame);
        Cancel();
        _preset = preset;
        _start = _clock.Now + preset.Delay.TotalMilliseconds;
        _frame = frame;
        _completed = completed;
        _enabled = enabled;
        _clock.Changed += Advance;
        _timer.Start();
        if (_clock.Policy.Mode != MotionMode.Standard || preset.Duration == TimeSpan.Zero || enabled?.Invoke() == false)
            Advance();
        else
            frame(0);
    }

    private void Advance()
    {
        if (_preset is not { } preset) return;
        var progress = _enabled?.Invoke() == false ? 1 : _clock.ProgressSince(_start, preset.Duration.TotalMilliseconds);
        if (progress < 1)
        {
            _frame!(preset.Ease(progress));
            return;
        }
        var finalFrame = _frame!;
        var completed = _completed;
        Cancel();
        var generation = _generation;
        finalFrame(1);
        if (_generation == generation) completed?.Invoke();
    }

    public void Cancel()
    {
        _generation++;
        _timer.Stop();
        _clock.Changed -= Advance;
        _preset = null;
        _frame = null;
        _completed = null;
        _enabled = null;
    }
}
