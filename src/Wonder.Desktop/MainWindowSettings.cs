// SPDX-License-Identifier: GPL-3.0-only
// Additional terms: see ADDITIONAL_TERMS.md in the repository root.

using Avalonia;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Themes.Fluent;
using Wonder.Core;
using Wonder.Workspace;

namespace Wonder.Desktop;

public sealed partial class MainWindow
{
    private readonly string _settingsPath;
    private readonly LauncherSettingsStore _settingsStore;
    private LauncherSettings _settings = new();
    private LauncherSettings _lastStoredSettings = new();
    private SettingsWindow? _settingsWindow;
    private string? _settingsError;
    private bool _settingsLoadFailed;
    private LauncherSettings? _appliedSettings;

    private void InitializeSettings()
    {
        ReadSettings();
        ActualThemeVariantChanged += (_, _) => ApplyPalette();
        ApplySettings();
    }

    private void ReadSettings()
    {
        if (ReadStoredSettings() is not { } stored) return;
        _settings = _lastStoredSettings = stored;
        _settingsLoadFailed = false;
        _settingsError = null;
    }

    private LauncherSettings? ReadStoredSettings()
    {
        try
        {
            return _settingsStore.Load();
        }
        catch (Exception ex) when (IsSettingsStorageError(ex))
        {
            Wonder.Core.LauncherDiagnostics.Warn("ReadSettings", ex);
            _settingsLoadFailed = true;
            _settingsError = $"设置读取失败，原文件已保留。\n{ex.Message}\n可修复文件后重试，或确认恢复默认设置。";
            return null;
        }
    }

    private void OpenSettings()
    {
        _workspace.CancelGesture();
        if (_settingsWindow != null)
        {
            if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
            _settingsWindow.Activate();
            return;
        }
        _settingsWindow = new SettingsWindow(_settings, _settingsPath, ChangeSettings, ResetSettings, RetrySettings, _instances,
            SetCurseForgeSessionKey, !string.IsNullOrWhiteSpace(GetCurseForgeApiKey())) { FontFamily = FontFamily };
        _settingsWindow.UpdateStatus(_settingsError, _settingsLoadFailed);
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show(this);
    }

    private void ChangeSettings(LauncherSettings settings)
    {
        if (_settingsLoadFailed) return;
        _settings = settings;
        _settingsWindow?.SetValues(_settings);
        ApplySettings();
        SaveSettings();
    }

    internal WorkspacePresetAppearance? GetPresetAppearance(WorkspaceView view) =>
        view == _workspace && !_settingsLoadFailed ? new(_settings.Theme, _settings.Accent, _settings.InterfaceStyle) : null;

    internal string? ApplyPresetAppearance(WorkspaceView view, WorkspacePresetAppearance appearance)
    {
        if (GetPresetAppearance(view) is null) return "当前无法安全写入外观设置，可以单独应用布局。";
        var stored = ReadStoredSettings();
        if (stored is null)
        {
            _settingsWindow?.UpdateStatus(_settingsError, _settingsLoadFailed);
            UpdateStorageStatus();
            return "外观未应用。可以取消勾选外观后单独应用布局。\n" + _settingsError;
        }
        var hasUnsavedChanges = _settings != _lastStoredSettings;
        if (hasUnsavedChanges && stored != _lastStoredSettings && stored != _settings)
            return "本机有尚未保存的设置，磁盘设置也已更改。外观未应用。可以取消勾选外观后单独应用布局。";
        var candidate = appearance.ApplyTo(hasUnsavedChanges ? _settings : stored);
        if (!SaveSettings(candidate)) return "外观未应用。可以取消勾选外观后单独应用布局。\n" + _settingsError;
        _settings = candidate;
        _settingsWindow?.SetValues(candidate);
        ApplySettings();
        return null;
    }

    private void ApplySettings()
    {
        var previous = _appliedSettings;
        _appliedSettings = _settings;
        WonderMotion.Configure(_settings.MotionMode, _settings.MotionSpeedPercent);
        if (previous?.DownloadSource != _settings.DownloadSource ||
            previous.ConcurrentDownloads != _settings.ConcurrentDownloads ||
            previous.DownloadConnections != _settings.DownloadConnections ||
            previous.DownloadRetries != _settings.DownloadRetries)
        {
            _downloads.SetOptions(new DownloadOptions
            {
                Source = _settings.DownloadSource, ConcurrentFiles = _settings.ConcurrentDownloads,
                ConnectionsPerFile = _settings.DownloadConnections, RetryCount = _settings.DownloadRetries
            });
        }
        if (previous?.DefaultResourceProvider != _settings.DefaultResourceProvider)
            _downloadCenter?.SetResourceProvider(_settings.DefaultResourceProvider);
        if (previous?.Theme != _settings.Theme && Avalonia.Application.Current is { } application)
        {
            application.RequestedThemeVariant = _settings.Theme switch
            {
                LauncherTheme.Light => ThemeVariant.Light,
                LauncherTheme.Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default
            };
        }
        if (previous?.Theme != _settings.Theme || previous.Accent != _settings.Accent || previous.InterfaceStyle != _settings.InterfaceStyle)
            ApplyPalette();
        _workspace.ApplySettings(_settings);
        if (previous?.InstanceLayout != _settings.InstanceLayout)
            _instanceManager?.SetLayout(_settings.InstanceLayout);
        if (previous?.WorkspacePadding != _settings.WorkspacePadding)
            _workspace.Margin = new Thickness(_settings.WorkspacePadding);
    }

    private void ApplyPalette()
    {
        Palette.Apply(ActualThemeVariant == ThemeVariant.Light, _settings.Accent, _settings.InterfaceStyle);
        if (Avalonia.Application.Current is not { } application) return;
        foreach (var theme in application.Styles.OfType<FluentTheme>())
            foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
            {
                if (!theme.Palettes.TryGetValue(variant, out var palette))
                    theme.Palettes[variant] = palette = new ColorPaletteResources();
                palette.Accent = Palette.AccentFor(_settings.Accent, variant == ThemeVariant.Light);
            }
    }

    private bool SaveSettings(LauncherSettings? candidate = null)
    {
        try
        {
            var settings = candidate ?? _settings;
            _settingsStore.Save(settings);
            _lastStoredSettings = settings;
            _settingsLoadFailed = false;
            _settingsError = null;
        }
        catch (Exception ex) when (IsSettingsStorageError(ex))
        {
            Wonder.Core.LauncherDiagnostics.Warn("SaveSettings", ex);
            _settingsError = $"设置尚未保存。检查文件和目录的写入权限后点击重试。\n{ex.Message}";
        }
        _settingsWindow?.UpdateStatus(_settingsError, _settingsLoadFailed);
        UpdateStorageStatus();
        return _settingsError is null;
    }

    private void RetrySettings()
    {
        if (_settingsLoadFailed)
        {
            ReadSettings();
            ApplySettings();
            _settingsWindow?.SetValues(_settings);
            _settingsWindow?.UpdateStatus(_settingsError, _settingsLoadFailed);
            UpdateStorageStatus();
        }
        else SaveSettings();
    }

    private void ResetSettings()
    {
        // The window asks for confirmation before replacing an unreadable file.
        // From this point Retry means retry the confirmed write, not reload the bad file.
        _settingsLoadFailed = false;
        _settings = new LauncherSettings { LastStartupLogoDate = _settings.LastStartupLogoDate };
        ApplySettings();
        _settingsWindow?.SetValues(_settings);
        SaveSettings();
    }

    private static bool IsSettingsStorageError(Exception ex) => ex is System.IO.IOException or UnauthorizedAccessException or System.Text.Json.JsonException or InvalidDataException or ArgumentException;
}
