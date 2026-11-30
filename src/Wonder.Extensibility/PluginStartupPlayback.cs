// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.Globalization;
using Wonder.Extensibility.Contracts;

namespace Wonder.Extensibility;

/// <summary>Pure presentation timing shared by native playback and deterministic tests.</summary>
public sealed class PluginStartupPlayback
{
    private readonly (PluginStartupStep Step, int[] Characters)[] _steps;
    public double DurationMilliseconds { get; }
    public double DesktopFadeMilliseconds { get; }
    public sealed record Line(string Text, string? Color, bool CursorVisible);

    public PluginStartupPlayback(IEnumerable<PluginStartupSequence> sequences)
    {
        var items = sequences.ToArray();
        _steps = items.SelectMany(sequence => sequence.Steps)
            .Select(step => (step, StringInfo.ParseCombiningCharacters(step.Text))).ToArray();
        DurationMilliseconds = _steps.Sum(item => Typing(item) + Blinking(item.Step) + item.Step.HoldMilliseconds);
        DesktopFadeMilliseconds = 180 + items.Select(sequence => sequence.DesktopFadeExtraMilliseconds).DefaultIfEmpty(0).Max();
    }

    public IReadOnlyList<Line> Read(double elapsedMilliseconds)
    {
        var remaining = Math.Max(0, elapsedMilliseconds);
        var lines = new List<Line>();
        foreach (var item in _steps)
        {
            var step = item.Step;
            if (step.ReplacePreviousLine && lines.Count > 0) lines.RemoveAt(lines.Count - 1);
            var typing = Typing(item);
            var blinking = Blinking(step);
            var duration = typing + blinking + step.HoldMilliseconds;
            var count = step.CharacterMilliseconds == 0 ? item.Characters.Length :
                Math.Min(item.Characters.Length, (int)(Math.Min(remaining, typing) / step.CharacterMilliseconds));
            var end = count == item.Characters.Length ? step.Text.Length : item.Characters[count];
            var cursor = remaining >= typing && remaining < typing + blinking &&
                (int)((remaining - typing) / step.CursorBlinkMilliseconds) % 2 == 0;
            lines.Add(new(step.Text[..end], step.Color, cursor));
            if (remaining < duration) break;
            remaining -= duration;
        }
        return lines.AsReadOnly();
    }

    public double DesktopOpacity(double elapsedMilliseconds) =>
        Math.Clamp((elapsedMilliseconds - DurationMilliseconds) / DesktopFadeMilliseconds, 0, 1);

    private static double Typing((PluginStartupStep Step, int[] Characters) item) =>
        item.Characters.Length * item.Step.CharacterMilliseconds;
    private static double Blinking(PluginStartupStep step) => step.CursorBlinkCount * 2 * step.CursorBlinkMilliseconds;
}
