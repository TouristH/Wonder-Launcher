// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
namespace Wonder.Extensibility.Contracts;

/// <summary>A declarative startup presentation, registered during Activate and played only on host startup.</summary>
public sealed record PluginStartupSequence
{
    public IReadOnlyList<PluginStartupStep> Steps { get; init; } = [];
    /// <summary>Additional desktop fade time beyond the host's normal 180 milliseconds.</summary>
    public double DesktopFadeExtraMilliseconds { get; init; }
}

/// <summary>One terminal line. Timing uses a monotonic clock; holds delay desktop readiness, not the UI thread.</summary>
public sealed record PluginStartupStep(string Text)
{
    public double CharacterMilliseconds { get; init; } = 20;
    public int CursorBlinkCount { get; init; }
    public double CursorBlinkMilliseconds { get; init; } = 250;
    public double HoldMilliseconds { get; init; }
    public bool ReplacePreviousLine { get; init; }
    /// <summary>Null uses the host terminal's text colour; otherwise #RRGGBB.</summary>
    public string? Color { get; init; }
}
