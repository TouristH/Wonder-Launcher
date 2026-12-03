// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

namespace Wonder.UI;

/// <summary>Tracks logical milliseconds at the chosen playback speed on the owning UI thread.</summary>
public sealed class MotionClock(TimeProvider time)
{
    private long _changedAt = time.GetTimestamp();
    private double _elapsedAtChange;
    public MotionPolicy Policy { get; private set; } = new();
    public double Now => ElapsedAt(time.GetTimestamp());
    public event Action? Changed;

    public void Configure(MotionPolicy policy)
    {
        ArgumentNullException.ThrowIfNull(policy);
        if (policy == Policy) return;
        var now = time.GetTimestamp();
        _elapsedAtChange = ElapsedAt(now);
        _changedAt = now;
        Policy = policy;
        Changed?.Invoke();
    }

    public double ProgressSince(double start, double milliseconds) =>
        Policy.Mode == MotionMode.Standard && milliseconds > 0 ? Math.Clamp((Now - start) / milliseconds, 0, 1) : 1;

    private double ElapsedAt(long timestamp) => _elapsedAtChange +
        time.GetElapsedTime(_changedAt, timestamp).TotalMilliseconds * Policy.SpeedPercent / 100;
}
