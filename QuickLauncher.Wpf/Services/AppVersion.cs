using System;
using System.Reflection;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// 当前应用版本。
///
/// 界面上显示和更新比较都用这里，避免 InformationalVersion 带 git 哈希
/// 导致版本号显示成一长串。
/// </summary>
public static class AppVersion
{
    /// <summary>当前版本（主.次.修订）。</summary>
    public static Version Current { get; } = Parse();

    /// <summary>当前版本文本，例如 v1.1.0。</summary>
    public static string Text => "v" + Current.ToString(3);

    private static Version Parse()
    {
        var text = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;

        if (string.IsNullOrWhiteSpace(text))
            text = Assembly.GetExecutingAssembly().GetName().Version?.ToString();

        if (string.IsNullOrWhiteSpace(text))
            return new Version(0, 0, 0);

        // InformationalVersion 可能是 "1.1.0+commithash" 或 "1.1.0-beta"
        var plus = text.IndexOf('+');
        if (plus > 0) text = text[..plus];
        var dash = text.IndexOf('-');
        if (dash > 0) text = text[..dash];

        return UpdateService.ParseVersion(text) ?? new Version(0, 0, 0);
    }
}
