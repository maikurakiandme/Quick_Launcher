using System.IO;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// 定位配置文件所在位置。
///
/// 顺序：程序所在目录 → 向上找 folders.json → 向上找模板 folders.example.json。
/// 与 v1.0 PowerShell 入口（launcher.ps1）保持一致。
/// </summary>
public static class ConfigLocator
{
    /// <summary>用户配置文件名。</summary>
    public const string ConfigFileName = "folders.json";

    /// <summary>随程序发布的模板文件名（永远不会被覆盖写）。</summary>
    public const string ExampleFileName = "folders.example.json";

    /// <summary>应用设置文件名（与配置文件同目录）。</summary>
    public const string SettingsFileName = "settings.json";

    /// <summary>
    /// 决定使用哪个配置文件。
    /// </summary>
    /// <param name="baseDirectory">程序所在目录。</param>
    public static string ResolveConfigPath(string baseDirectory)
    {
        var local = Path.Combine(baseDirectory, ConfigFileName);
        if (File.Exists(local)) return local;

        return FindUpward(baseDirectory, ConfigFileName)
            ?? FindUpward(baseDirectory, ExampleFileName)
            ?? local;
    }

    /// <summary>配置文件所在目录（设置文件与日志都放这里）。</summary>
    public static string ResolveSettingsPath(string configPath)
    {
        var dir = Path.GetDirectoryName(configPath);
        return Path.Combine(string.IsNullOrEmpty(dir) ? AppContext.BaseDirectory : dir, SettingsFileName);
    }

    /// <summary>向上逐级查找指定文件名。</summary>
    public static string? FindUpward(string baseDirectory, string fileName)
    {
        var dir = new DirectoryInfo(baseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, fileName);
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        return null;
    }
}
