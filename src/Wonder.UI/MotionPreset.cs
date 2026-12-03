// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

namespace Wonder.UI;

public enum MotionEasing { Linear, CubicOut, QuadraticIn, QuadraticOut }

/// <summary>Duration at normal speed and easing for a decorative transition.</summary>
public sealed record MotionPreset
{
    public TimeSpan Duration { get; }
    public TimeSpan Delay { get; }
    public MotionEasing Easing { get; }

    public MotionPreset(TimeSpan duration, MotionEasing easing = MotionEasing.Linear, TimeSpan delay = default)
    {
        if (duration < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(duration));
        if (delay < TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(delay));
        if (!Enum.IsDefined(easing)) throw new ArgumentOutOfRangeException(nameof(easing));
        Duration = duration;
        Delay = delay;
        Easing = easing;
    }

    public double Ease(double progress)
    {
        var t = Math.Clamp(progress, 0, 1);
        return Easing switch
        {
            MotionEasing.CubicOut => 1 - (1 - t) * (1 - t) * (1 - t),
            MotionEasing.QuadraticIn => t * t,
            MotionEasing.QuadraticOut => 1 - (1 - t) * (1 - t),
            _ => t
        };
    }
}
