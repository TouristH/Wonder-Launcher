// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Wonder.Extensibility.Contracts;

namespace Wonder.Extensibility;

public sealed partial class PluginManager
{
    public IReadOnlyList<PluginStartupSequence> StartupSequences
    {
        get
        {
            lock (_gate)
                return _running.OrderBy(item => item.Key, StringComparer.Ordinal)
                    .Select(item => item.Value.Context.StartupSequence).OfType<PluginStartupSequence>().ToArray();
        }
    }

    private static PluginStartupSequence ValidateStartup(PluginStartupSequence sequence)
    {
        ArgumentNullException.ThrowIfNull(sequence);
        if (!InRange(sequence.DesktopFadeExtraMilliseconds, 0, 2000) || sequence.Steps is not { Count: > 0 and <= 16 } ||
            sequence.Steps.Any(step => step is null || !HasText(step.Text, 512) || step.Text.Any(char.IsControl) ||
                !InRange(step.CharacterMilliseconds, 0, 200) || step.CursorBlinkCount is < 0 or > 8 ||
                !InRange(step.CursorBlinkMilliseconds, 50, 1000) || !InRange(step.HoldMilliseconds, 0, 10_000) ||
                step.Color is not null && !Color(step.Color)))
            throw new InvalidDataException("插件启动序列的文字、颜色或时间无效。");
        var snapshot = sequence with { Steps = Array.AsReadOnly(sequence.Steps.ToArray()) };
        if (new PluginStartupPlayback([snapshot]).DurationMilliseconds > 60_000)
            throw new InvalidDataException("插件启动序列不能超过一分钟。");
        return snapshot;
    }
}
