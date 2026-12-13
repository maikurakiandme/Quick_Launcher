using System;
using System.IO;
using QuickLauncher.Wpf.Models;
using QuickLauncher.Wpf.Services;
using Xunit;

namespace QuickLauncher.Tests;

/// <summary>应用设置（settings.json）的读写行为。</summary>
public sealed class SettingsTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ql-settings-" + Guid.NewGuid().ToString("N"));

    public SettingsTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void Missing_file_yields_defaults()
    {
        var settings = SettingsService.Load(Path.Combine(_dir, "settings.json"));

        Assert.Equal(AppTheme.System, settings.Theme);
        Assert.False(settings.AutoLaunchOnStartup);
        Assert.False(settings.CheckUpdateOnStartup);
        Assert.False(settings.AutoExitAfterLaunch);
    }

    [Fact]
    public void Corrupt_file_does_not_break_startup()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{ this is not json");

        var settings = SettingsService.Load(path);

        Assert.Equal(AppTheme.System, settings.Theme);
    }

    [Fact]
    public void Round_trips_theme_and_switches()
    {
        var path = Path.Combine(_dir, "settings.json");

        var settings = SettingsService.Load(path);
        settings.Theme = AppTheme.Dark;
        settings.AutoLaunchOnStartup = true;
        settings.CheckUpdateOnStartup = true;
        settings.AutoExitAfterLaunch = true;
        SettingsService.Save(settings, path);

        var reloaded = SettingsService.Load(path);

        Assert.Equal(AppTheme.Dark, reloaded.Theme);
        Assert.True(reloaded.AutoLaunchOnStartup);
        Assert.True(reloaded.CheckUpdateOnStartup);
        Assert.True(reloaded.AutoExitAfterLaunch);
    }

    [Fact]
    public void Writes_auto_exit_flag_in_lowercase()
    {
        var path = Path.Combine(_dir, "settings.json");
        var settings = SettingsService.Load(path);
        settings.AutoExitAfterLaunch = true;
        SettingsService.Save(settings, path);

        var json = File.ReadAllText(path);

        Assert.Contains("\"autoExitAfterLaunch\"", json);
    }

    [Fact]
    public void Writes_the_theme_as_a_readable_name()
    {
        var path = Path.Combine(_dir, "settings.json");
        var settings = SettingsService.Load(path);
        settings.Theme = AppTheme.Light;
        SettingsService.Save(settings, path);

        var json = File.ReadAllText(path);

        Assert.Contains("\"theme\"", json);
        Assert.Contains("Light", json);
        Assert.DoesNotContain("\"theme\": 1", json, StringComparison.Ordinal);
    }

    [Fact]
    public void Settings_live_next_to_the_config_file()
    {
        var config = Path.Combine(_dir, "folders.json");
        File.WriteAllText(config, "{}");

        var settingsPath = ConfigLocator.ResolveSettingsPath(config);

        Assert.Equal(Path.Combine(_dir, "settings.json"), settingsPath);
    }
}
