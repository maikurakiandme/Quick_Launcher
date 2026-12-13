using System;
using System.Windows;
using Microsoft.Win32;
using QuickLauncher.Wpf.Models;
using Application = System.Windows.Application;

namespace QuickLauncher.Wpf.Theme;

/// <summary>
/// 主题管理器：负责加载 / 替换 Fluent 配色字典。
///
/// 约定：
/// - Colors.Light.xaml 与 Colors.Dark.xaml 的 key 集合必须完全一致；
/// - 控件样式一律用 DynamicResource 引用配色，切换主题即可整体换肤；
/// - 新增主题时，先在 AGENTS.md 的「Fluent 设计规范」里登记。
/// </summary>
public static class ThemeManager
{
    private const string LightSource = "Theme/Colors.Light.xaml";
    private const string DarkSource = "Theme/Colors.Dark.xaml";
    private const string ControlsSource = "Theme/Controls.xaml";

    private static ResourceDictionary? _activeTheme;

    /// <summary>
    /// 主题资源用 pack URI 定位，指向本程序集。
    ///
    /// 不能用相对路径（"Theme/Colors.Light.xaml"）：那会按「入口程序集」解析，
    /// 在测试宿主里就会找不到资源。
    /// </summary>
    public static Uri PackUri(string relativePath)
    {
        var assemblyName = typeof(ThemeManager).Assembly.GetName().Name ?? "QuickLauncher";
        return new Uri($"pack://application:,,,/{assemblyName};component/{relativePath}");
    }

    /// <summary>当前主题模式（用户选择值，可能为跟随系统）。</summary>
    public static AppTheme CurrentMode { get; private set; } = AppTheme.System;

    /// <summary>当前实际生效的是不是深色。</summary>
    public static bool IsDark { get; private set; }

    /// <summary>主题变化事件（窗口据此重新应用 DWM 深色标题栏）。</summary>
    public static event EventHandler? ThemeChanged;

    /// <summary>应用主题。</summary>
    public static void Apply(AppTheme mode)
    {
        CurrentMode = mode;
        IsDark = mode switch
        {
            AppTheme.Dark => true,
            AppTheme.Light => false,
            _ => SystemUsesDarkTheme(),
        };

        var app = Application.Current;
        if (app is null) return;

        EnsureControlStyles(app);

        var source = IsDark ? DarkSource : LightSource;
        var dict = new ResourceDictionary { Source = PackUri(source) };

        var merged = app.Resources.MergedDictionaries;
        if (_activeTheme is not null && merged.Contains(_activeTheme))
        {
            merged[merged.IndexOf(_activeTheme)] = dict;
        }
        else
        {
            merged.Insert(0, dict);
        }

        _activeTheme = dict;
        ThemeChanged?.Invoke(null, EventArgs.Empty);
    }

    /// <summary>
    /// 确保 Fluent 控件样式字典已加载。
    /// 正常运行时 App.xaml 已经合并过，这里做幂等保护（测试环境里没有 App.xaml）。
    /// </summary>
    private static void EnsureControlStyles(Application app)
    {
        var merged = app.Resources.MergedDictionaries;
        foreach (var d in merged)
        {
            var src = d.Source?.OriginalString ?? "";
            if (src.Contains("Controls.xaml", StringComparison.OrdinalIgnoreCase))
                return;
        }

        merged.Add(new ResourceDictionary { Source = PackUri(ControlsSource) });
    }

    /// <summary>读取系统的浅色 / 深色设置。</summary>
    public static bool SystemUsesDarkTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            if (key?.GetValue("AppsUseLightTheme") is int light)
                return light == 0;
        }
        catch
        {
            // 读不到就按浅色处理。
        }
        return false;
    }
}
