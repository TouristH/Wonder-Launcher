// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using Avalonia.Controls;
using Avalonia.Threading;
using Wonder.Extensibility;
using Wonder.Extensibility.Contracts;
using Wonder.Desktop.Components;
using Wonder.Workspace;

namespace Wonder.Desktop;

public sealed partial class MainWindow
{
    private readonly PluginManager _plugins;
    private PluginManagerWindow? _pluginManagerWindow;
    private PluginComponentBridge? _pluginComponents;
    private readonly PluginObservationHub _pluginObservations = new();
    private PluginDesktopObservation? _pluginInput;

    private static void EnsurePluginDirectory() => System.IO.Directory.CreateDirectory(LauncherDataPaths.PluginsDirectory);

    private PluginManager RegisterPluginComponents(ComponentRegistry registry, string dataDirectory)
    {
        var manager = new PluginManager(dataDirectory,
            reservedComponentIds: registry.Definitions.Select(definition => definition.Id).Append(ComponentIds.Plugins),
            observationProvider: ReadPluginObservation,
            reviewInstance: ReviewPluginInstance, openInstanceSettings: OpenPluginInstanceSettings);
        PluginComponents.Register(registry, manager, OpenPluginManager);
        Opened += (_, _) => LoadStartupPlugins(manager);
        return manager;
    }

    private PluginObservationSnapshot ReadPluginObservation() => _pluginObservations.Read() with
    {
        GameRun = _instances.LatestGameRun is { } run
            ? new(run.Id, run.InstanceId, run.Name, run.StartedAt, run.Duration, run.Running) : null
    };

    private PluginInstanceReview? ReviewPluginInstance()
    {
        if (_instances.SelectedInstance is not { } instance) return null;
        var settings = instance.EffectiveSettings;
        return new(instance.Id, instance.Name, instance.GameVersion,
            instance.ModLoaders.Count == 0 ? "无" : string.Join(" · ", instance.ModLoaders.Select(loader => $"{loader.Name} {loader.Version}")),
            settings.JavaPath, settings.MaximumMemoryMb);
    }

    private bool OpenPluginInstanceSettings(string id)
    {
        if (!Dispatcher.UIThread.CheckAccess() || !_instances.Catalog.Instances.Any(instance => instance.Id == id)) return false;
        OpenInstanceManager();
        _instanceManager!.ShowMemorySettings(id);
        return true;
    }

    private void InitializePluginComponents()
    {
        _pluginComponents = new PluginComponentBridge(_workspace);
        _pluginInput = new PluginDesktopObservation(this, _pluginObservations);
        _workspace.InteractionObserved += PluginInteractionObserved;
        _workspace.Components.ActionInvoked += PluginComponentActionObserved;
        _instances.Changed += PluginInstanceChanged;
        PluginInstanceChanged(this, EventArgs.Empty);
        _plugins.Changed += PluginComponentsChanged;
        Closed += (_, _) =>
        {
            WithdrawPluginGuide();
            _plugins.Changed -= PluginComponentsChanged;
            _instances.Changed -= PluginInstanceChanged;
            _workspace.InteractionObserved -= PluginInteractionObserved;
            _workspace.Components.ActionInvoked -= PluginComponentActionObserved;
            _pluginInput.Dispose();
        };
    }

    private void RegisterPluginShutdown() => Closed += (_, _) =>
    {
        WithdrawPluginGuide();
        _pluginManagerWindow?.Close();
        _plugins.Dispose();
    };

    private void PluginInteractionObserved(string kind, string target, string? detail) =>
        _pluginObservations.RecordInteraction(kind, target, detail);

    private void PluginComponentActionObserved(string definitionId, string actionId) =>
        _pluginObservations.RecordInteraction("component.action",
            _workspace.Components.Registry.Find(definitionId)?.Definition.Title ?? definitionId, actionId);

    private void PluginInstanceChanged(object? sender, EventArgs args)
    {
        _pluginObservations.SetInstanceCount(_instances.AvailableInstanceCount);
        var selected = _instances.SelectedInstance;
        _pluginObservations.SetSelectedInstance(selected is null ? null : new(selected.Id, selected.Name));
    }

    private void PluginComponentsChanged(object? sender, EventArgs args)
    {
        void Refresh()
        {
            if (_workspaceStorageClosed) return;
            if (_loadingStartupPlugins) return;
            if (_startupPlayback is not null && _startupContributions.Any(sequence =>
                !_plugins.StartupSequences.Contains(sequence)))
            {
                FinishPluginStartup();
                return;
            }
            if (_deferPluginComponents) return;
            _pluginComponents!.Synchronize(_plugins.Components, _plugins.Error is null ? _plugins.Plugins : null);
            SynchronizePluginGuides();
        }
        if (Dispatcher.UIThread.CheckAccess()) Refresh();
        else Dispatcher.UIThread.Post(Refresh);
    }

    private void OpenPluginManager()
    {
        _workspace.CancelGesture();
        if (_pluginManagerWindow is not null)
        {
            if (_pluginManagerWindow.WindowState == WindowState.Minimized)
                _pluginManagerWindow.WindowState = WindowState.Normal;
            _pluginManagerWindow.Activate();
            return;
        }
        _pluginManagerWindow = new PluginManagerWindow(_plugins, OpenPluginGuide) { FontFamily = FontFamily };
        _pluginManagerWindow.Closed += (_, _) => _pluginManagerWindow = null;
        _pluginManagerWindow.Show(this);
    }
}
