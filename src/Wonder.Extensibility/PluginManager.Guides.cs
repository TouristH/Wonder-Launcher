// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Wonder.Extensibility.Contracts;

namespace Wonder.Extensibility;

public sealed partial class PluginManager
{
    /// <summary>Guides supplied by successfully activated plugins in the current generation.</summary>
    public IReadOnlyList<PluginGuideContribution> Guides
    {
        get
        {
            lock (_gate)
                return _running.OrderBy(item => item.Key, StringComparer.Ordinal)
                    .Where(item => item.Value.Context.Guide is not null)
                    .Select(item => new PluginGuideContribution(item.Key, item.Value.Context.Guide!)).ToArray();
        }
    }

    private static PluginGuideRegistration ValidateGuide(PluginGuideRegistration guide)
    {
        ArgumentNullException.ThrowIfNull(guide);
        if (!HasText(guide.Title, 256) || guide.Title.Any(char.IsControl) || guide.Complete is null ||
            !Enum.IsDefined(guide.CompletionTarget) || guide.Steps is not { Count: > 0 and <= 32 })
            throw new InvalidDataException("插件引导的标题、完成动作或步骤无效。");

        var steps = guide.Steps.ToArray();
        if (steps.Length is < 1 or > 32 || guide.StartStep < 0 || guide.StartStep >= steps.Length ||
            steps.Any(step => step is null || !HasText(step.Text, 2048) || step.Text.Any(char.IsControl) ||
                !Enum.IsDefined(step.Target) || step.ActionLabel is null || step.ActionLabel.Length > 80 ||
                step.ActionLabel.Any(char.IsControl) || !InRange(step.HoldMilliseconds, 0, 60_000)))
            throw new InvalidDataException("插件引导的文字、导航目标、停留时间或起始步骤无效。");

        return guide with { Steps = Array.AsReadOnly(steps) };
    }
}
