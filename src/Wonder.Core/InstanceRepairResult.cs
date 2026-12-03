// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

namespace Wonder.Core;

/// <summary>JavaPath is offered when the configured Java needs a replacement.</summary>
public sealed record InstanceRepairResult(string? JavaPath, IReadOnlyList<string> Notes)
{
    public bool NeedsAttention { get; init; }
}
