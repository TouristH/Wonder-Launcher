// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

namespace Wonder.Extensibility.Contracts;

/// <summary>
/// Entry point for a trusted local plugin. Activation and disposal must return promptly.
/// Dispose releases all activity and references acquired during activation.
/// </summary>
public interface IWonderPlugin : IDisposable
{
    void Activate(IPluginContext context);
}

/// <summary>Optional configuration updates that retain the activation, guide and scene state.</summary>
public interface IPluginConfigurationHandler
{
    /// <summary>Validate and prepare without mutating live state. The host persists the configuration before Apply.</summary>
    PluginConfigurationUpdate PrepareConfiguration(string configurationJson);
}

/// <summary>
/// Complete replacement component declarations and a synchronous commit. Apply must either succeed
/// or leave the live configuration unchanged. Guides and startup contributions remain registered.
/// </summary>
public sealed record PluginConfigurationUpdate(IReadOnlyList<PluginComponentRegistration> Components, Action Apply);

public interface IPluginContext
{
    /// <summary>The current configuration JSON. Saving restarts plugins without IPluginConfigurationHandler.</summary>
    string ConfigurationJson { get; }

    /// <summary>A persistent directory reserved for the plugin's data.</summary>
    string DataDirectory { get; }

    /// <summary>Adds a message to the plugin manager's recent activity.</summary>
    void Log(string message);

    /// <summary>
    /// Returns a thread-safe snapshot of launcher interaction, or null when unavailable.
    /// Coordinates describe the named launcher window in device-independent pixels.
    /// No keyboard contents, credentials, game input or activity in other applications is included.
    /// </summary>
    PluginObservationSnapshot? GetObservation() => null;

    /// <summary>Read the selected instance's settings in response to a player action.</summary>
    PluginInstanceReview? ReviewSelectedInstance() => null;

    /// <summary>Open the settings of the named instance in response to a player action on the UI thread.</summary>
    bool OpenInstanceSettings(string instanceId) => false;

    /// <summary>
    /// Registers a declarative desktop component during the synchronous Activate call (API 2).
    /// Its definition ID must begin with the plugin ID and a dot. The host removes registrations
    /// when activation fails or the plugin stops. Stopping removes its library entries and shortcuts;
    /// independent plugin data remains in DataDirectory.
    /// </summary>
    void RegisterComponent(PluginComponentRegistration registration) =>
        throw new NotSupportedException("This host does not support plugin components.");

    /// <summary>
    /// Registers one optional startup sequence during Activate. Returns false on hosts without this feature.
    /// Runtime enabling and configuration reload register it for the next host startup, without replaying it.
    /// </summary>
    bool RegisterStartupSequence(PluginStartupSequence sequence) => false;

    /// <summary>
    /// Registers one optional host-presented guide during the synchronous Activate call.
    /// Returns false on hosts without this feature. Navigation is limited to PluginGuideTarget values.
    /// </summary>
    bool RegisterGuide(PluginGuideRegistration guide) => false;
}
