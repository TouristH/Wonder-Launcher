// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.
using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Wonder.Core;
using Wonder.Extensibility;
using Wonder.Extensibility.Contracts;

namespace Wonder.Desktop;

public sealed partial class MainWindow
{
    private bool _loadingStartupPlugins;
    private bool _deferPluginComponents;
    private bool _pluginStartupRequested;
    private PluginStartupPlayback? _startupPlayback;
    private IReadOnlyList<PluginStartupSequence> _startupContributions = [];
    private PluginStartupView? _startupView;
    private Control? _startupDesktop;
    private Grid? _startupContainer;
    private DispatcherTimer? _startupTimer;
    private readonly Stopwatch _startupClock = new();
    private bool _startupDesktopRevealed;
    private bool _startupDesktopEnabled;
    private double _startupDesktopOpacity;

    private void LoadStartupPlugins(PluginManager manager)
    {
        _loadingStartupPlugins = _deferPluginComponents = _pluginStartupRequested = true;
        try { manager.Refresh(); }
        finally { _loadingStartupPlugins = false; }
        TryStartPluginStartup();
    }

    private void TryStartPluginStartup()
    {
        if (!_pluginStartupRequested || _startupLogoActive || _workspaceStorageClosed) return;
        _pluginStartupRequested = false;
        _startupContributions = _plugins.StartupSequences;
        if (_startupContributions.Count == 0 || Content is not Control desktop)
        {
            _deferPluginComponents = false;
            PluginComponentsChanged(this, EventArgs.Empty);
            return;
        }
        var host = new PluginStartupSequence
        {
            Steps = [new("Wonder Launcher " + LauncherBuildInfo.Version),
                new("工作区已读取。"), new("插件已载入。")]
        };
        _startupPlayback = new PluginStartupPlayback(new[] { host }.Concat(_startupContributions));
        _startupDesktop = desktop;
        _startupDesktopEnabled = desktop.IsEnabled;
        _startupDesktopOpacity = desktop.Opacity;
        desktop.IsVisible = false;
        desktop.IsEnabled = false;
        _startupView = new PluginStartupView();
        _startupContainer = new Grid();
        Content = null;
        _startupContainer.Children.Add(desktop);
        _startupContainer.Children.Add(_startupView);
        Content = _startupContainer;
        _startupClock.Restart();
        _startupTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(16) };
        _startupTimer.Tick += TickPluginStartup;
        KeyDown += SkipPluginStartup;
        Closed += ClosePluginStartup;
        AdvancePluginStartup(0);
        _startupTimer.Start();
    }

    private void TickPluginStartup(object? sender, EventArgs args) => AdvancePluginStartup(_startupClock.Elapsed.TotalMilliseconds);

    internal void AdvancePluginStartup(double elapsedMilliseconds)
    {
        if (_startupPlayback is not { } playback || _startupDesktop is not { } desktop) return;
        if (elapsedMilliseconds < playback.DurationMilliseconds)
        {
            _startupView!.ShowLines(playback.Read(elapsedMilliseconds));
            return;
        }
        if (!_startupDesktopRevealed)
        {
            _startupDesktopRevealed = true;
            _startupView!.IsVisible = false;
            desktop.Opacity = 0;
            desktop.IsVisible = true;
            _deferPluginComponents = false;
            PluginComponentsChanged(this, EventArgs.Empty);
        }
        desktop.Opacity = playback.DesktopOpacity(elapsedMilliseconds) * _startupDesktopOpacity;
        if (playback.DesktopOpacity(elapsedMilliseconds) >= 1) FinishPluginStartup();
    }

    private void FinishPluginStartup()
    {
        StopPluginStartupClock();
        if (_startupDesktop is not { } desktop) return;
        _startupContainer!.Children.Remove(desktop);
        Content = desktop;
        desktop.IsVisible = true;
        desktop.IsEnabled = _startupDesktopEnabled;
        desktop.Opacity = _startupDesktopOpacity;
        _startupPlayback = null;
        _startupDesktop = null;
        _startupView = null;
        _startupContainer = null;
        _startupContributions = [];
        _deferPluginComponents = false;
        PluginComponentsChanged(this, EventArgs.Empty);
    }

    private void SkipPluginStartup(object? sender, KeyEventArgs args)
    {
        if (args.Key != Key.Escape) return;
        args.Handled = true;
        FinishPluginStartup();
    }

    private void ClosePluginStartup(object? sender, EventArgs args) => StopPluginStartupClock();

    private void StopPluginStartupClock()
    {
        _startupTimer?.Stop();
        if (_startupTimer is not null) _startupTimer.Tick -= TickPluginStartup;
        _startupTimer = null;
        _startupClock.Stop();
        KeyDown -= SkipPluginStartup;
        Closed -= ClosePluginStartup;
    }
}
