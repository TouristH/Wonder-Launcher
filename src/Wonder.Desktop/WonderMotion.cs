// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Wonder.UI;
using Wonder.UI.Avalonia;

namespace Wonder.Desktop;

internal static class WonderMotion
{
    internal static MotionClock Clock { get; } = new(TimeProvider.System);
    internal static MotionPolicy Policy => Clock.Policy;
    internal static bool DecorationsEnabled => Policy.Mode == MotionMode.Standard;
    internal static event Action? Changed;

    internal static double Now => Clock.Now;
    internal static MotionChannel CreateChannel() => new(Clock);

    internal static void Configure(MotionMode mode, int speedPercent)
    {
        if (Policy.Mode == mode && Policy.SpeedPercent == speedPercent) return;
        Clock.Configure(new MotionPolicy(mode, speedPercent));
        Changed?.Invoke();
    }

    internal static TimeSpan Duration(double milliseconds, bool decorative = true) => Policy.Duration(milliseconds, decorative);
}
