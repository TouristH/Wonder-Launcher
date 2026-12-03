// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

namespace Wonder.UI;

public static class WonderDesignTokens
{
    public const double BodySize = 12, LabelSize = 13, FormTitleSize = 17, PageTitleSize = 23, DialogTitleSize = 21;
    public const double BodyLineHeight = 19, CardRadius = 12, Hairline = 1;
    public const double ButtonHeight = 34, IconSize = 20, FieldSpacing = 6, ProgressHeight = 6;
    public const double CardPaddingX = 20, CardPaddingY = 16;
    public const double PressScale = .982;
    public const string MonoFamily = "Cascadia Mono,Consolas,monospace";
}

public enum MotionMode { Standard, Reduced, Off }

public sealed record MotionPolicy
{
    public const int MinimumSpeedPercent = 50;
    public const int DefaultSpeedPercent = 100;
    public const int MaximumSpeedPercent = 200;
    public MotionMode Mode { get; }
    public int SpeedPercent { get; }
    public MotionPolicy(MotionMode mode = MotionMode.Standard, int speedPercent = DefaultSpeedPercent)
    {
        if (!Enum.IsDefined(mode)) throw new ArgumentOutOfRangeException(nameof(mode));
        if (speedPercent is < MinimumSpeedPercent or > MaximumSpeedPercent) throw new ArgumentOutOfRangeException(nameof(speedPercent));
        Mode = mode;
        SpeedPercent = speedPercent;
    }

    public TimeSpan Duration(double milliseconds, bool decorative = true)
    {
        if (Mode == MotionMode.Off || Mode == MotionMode.Reduced && decorative) return TimeSpan.Zero;
        var duration = milliseconds * 100 / SpeedPercent;
        return TimeSpan.FromMilliseconds(Mode == MotionMode.Reduced ? Math.Min(80, duration) : duration);
    }
}
