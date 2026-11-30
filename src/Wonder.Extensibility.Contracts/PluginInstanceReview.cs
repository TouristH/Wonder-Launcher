// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

namespace Wonder.Extensibility.Contracts;

/// <summary>Settings of the instance selected by the player. No launch arguments or account data.</summary>
public sealed record PluginInstanceReview(string Id, string Name, string? MinecraftVersion, string? ModLoader,
    string? Java, int? MaximumMemoryMb);
