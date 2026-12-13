using System;
using System.Collections.Generic;
using System.IO;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// 首次运行时给用户准备的默认文件夹。
///
/// 规则：只放当前系统里真实存在、用户天天在用的目录（桌面 / 文档 / 下载），
/// 绝不写死 "YourName" 这种占位路径——那会让人以为软件坏了。
/// </summary>
public static class DefaultFolders
{
    /// <summary>按当前用户环境解析出的默认文件夹列表（已过滤掉不存在的）。</summary>
    public static IReadOnlyList<string> Resolve()
    {
        var result = new List<string>();

        Add(result, Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        Add(result, Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));

        // Downloads 不是 SpecialFolder 枚举里的成员，只能拼出来再判断是否存在。
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        if (!string.IsNullOrEmpty(profile))
            Add(result, Path.Combine(profile, "Downloads"));

        return result;
    }

    private static void Add(List<string> list, string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;

        try
        {
            if (!Directory.Exists(path)) return;
        }
        catch
        {
            // 权限 / 重定向目录导致的异常：跳过这一项，不影响其它。
            return;
        }

        if (list.Exists(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase))) return;
        list.Add(path);
    }
}
