// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
namespace Wonder.Extensibility.Contracts;

/// <summary>Host-owned destinations available to a declarative plugin guide.</summary>
public enum PluginGuideTarget
{
    None,
    Instances,
    InstanceMemory,
    InstanceLaunch,
    PluginConfiguration,
    InstanceOverview,
    InstanceLaunchLog
}

public enum PluginGuideResult { Completed, Skipped }

/// <summary>One guide message and an optional host-owned navigation action.</summary>
public sealed record PluginGuideStep(string Text)
{
    public PluginGuideTarget Target { get; init; }
    public string ActionLabel { get; init; } = "";
    public double HoldMilliseconds { get; init; } = 3300;
}

/// <summary>A guide registered synchronously during Activate; the host owns its window and navigation.</summary>
public sealed record PluginGuideRegistration(string Title, IReadOnlyList<PluginGuideStep> Steps,
    Action<PluginGuideResult> Complete)
{
    /// <summary>Zero-based step to resume when the guide is opened.</summary>
    public int StartStep { get; init; }
    /// <summary>Called by the host when advancing to a zero-based step, so the plugin can save progress.</summary>
    public Action<int>? StepChanged { get; init; }
    public PluginGuideTarget CompletionTarget { get; init; }
}

/// <summary>A current guide contribution paired with the plugin that owns its data and configuration.</summary>
public sealed record PluginGuideContribution(string PluginId, PluginGuideRegistration Guide);
