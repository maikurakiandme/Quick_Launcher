using System.Text.Json.Serialization;
using QuickLauncher.Wpf.ViewModels;

namespace QuickLauncher.Wpf.Models;

/// <summary>主题模式。</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum AppTheme
{
    /// <summary>跟随 Windows 的浅色 / 深色设置。</summary>
    System = 0,

    /// <summary>始终浅色。</summary>
    Light = 1,

    /// <summary>始终深色。</summary>
    Dark = 2,
}

/// <summary>
/// 应用设置（与 folders.json 分开存放，升级时不会被覆盖）。
/// </summary>
public sealed class AppSettings : ObservableObject
{
    private AppTheme _theme = AppTheme.System;
    private bool _autoLaunchOnStartup;
    private bool _checkUpdateOnStartup;
    private bool _autoExitAfterLaunch;

    /// <summary>界面主题。</summary>
    [JsonPropertyName("theme")]
    public AppTheme Theme
    {
        get => _theme;
        set => SetField(ref _theme, value);
    }

    /// <summary>启动应用后自动打开上次使用的分组。</summary>
    [JsonPropertyName("autoLaunchOnStartup")]
    public bool AutoLaunchOnStartup
    {
        get => _autoLaunchOnStartup;
        set => SetField(ref _autoLaunchOnStartup, value);
    }

    /// <summary>启动应用时自动检查更新（默认关闭，避免未经允许联网）。</summary>
    [JsonPropertyName("checkUpdateOnStartup")]
    public bool CheckUpdateOnStartup
    {
        get => _checkUpdateOnStartup;
        set => SetField(ref _checkUpdateOnStartup, value);
    }

    /// <summary>
    /// 启动（开 Tab）完成后自动退出程序（默认关闭）。
    /// 只有成功打开资源管理器窗口才会退出；失败或被中止都留在窗口里报错。
    /// </summary>
    [JsonPropertyName("autoExitAfterLaunch")]
    public bool AutoExitAfterLaunch
    {
        get => _autoExitAfterLaunch;
        set => SetField(ref _autoExitAfterLaunch, value);
    }
}
