using System;
using System.IO;
using System.Text.RegularExpressions;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// 配置里路径的展开规则。
///
/// 模板（folders.example.json）里写 %USERPROFILE%\Desktop 这种带变量的路径，
/// 这样任何用户克隆下来都能直接用——写死 C:\Users\YourName 只会让人以为软件坏了。
///
/// 规则：
/// 1. %VAR% 展开成环境变量；
/// 2. 兼容老模板里的 C:\Users\YourName\... 占位符，替换成当前用户的 profile。
///
/// 与 launcher.ps1（PowerShell 入口）保持 1:1。
/// </summary>
public static class PathExpander
{
    /// <summary>老模板里的占位用户目录（C:\Users\YourName\...）。</summary>
    private static readonly Regex LegacyUserMarker = new(
        @"(?<drive>[A-Za-z]:)?\\Users\\YourName",
        RegexOptions.IgnoreCase | RegexOptions.Compiled);

    /// <summary>展开路径里的环境变量与占位符。</summary>
    public static string Expand(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "";

        var expanded = Environment.ExpandEnvironmentVariables(path.Trim());

        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (string.IsNullOrEmpty(profile)) return expanded;

        // 老模板的占位符：...\Users\YourName\... → 当前用户的 profile 目录
        return LegacyUserMarker.Replace(expanded, m =>
        {
            var drive = m.Groups["drive"].Value;
            if (string.IsNullOrEmpty(drive)) return profile;

            // 盘符跟 profile 一致 → 直接用 profile；否则用当前用户名拼回去
            if (profile.StartsWith(drive, StringComparison.OrdinalIgnoreCase)) return profile;
            return drive + @"\Users\" + Environment.UserName;
        });
    }
}
