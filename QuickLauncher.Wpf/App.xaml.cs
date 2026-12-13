using System;
using System.Globalization;
using System.IO;
using System.Windows;
using Application = System.Windows.Application;
using QuickLauncher.Wpf.Services;
using QuickLauncher.Wpf.Theme;

namespace QuickLauncher.Wpf;

public partial class App : Application
{
    /// <summary>发布流程用：让程序把自己的 app 清单写出来。</summary>
    private const string ExportManifestArg = "--export-manifest";

    protected override void OnStartup(StartupEventArgs e)
    {
        // 助手模式：程序自己再启动一次来打补丁（--apply-patch / --install-msi）。
        // 必须在建任何窗口之前处理完——这个模式不开界面。
        if (UpdateRunner.IsHelperMode(e.Args))
        {
            var code = UpdateRunner.Run(e.Args);
            Shutdown(code);
            return;
        }

        // 发布流程会跑一次 `QuickLauncher.exe --export-manifest <目录>`：
        // 由程序自己生成 app 清单，保证发布端与客户端的格式永远一致。
        var exportIndex = Array.FindIndex(e.Args, a =>
            string.Equals(a, ExportManifestArg, StringComparison.OrdinalIgnoreCase));
        if (exportIndex >= 0)
        {
            ExportManifest(e.Args, exportIndex);
            Shutdown(0);
            return;
        }

        // 界面统一中文：系统对话框（选择文件夹、MessageBox 的「是/否」）也跟着变中文。
        var zh = new CultureInfo("zh-CN");
        CultureInfo.DefaultThreadCurrentCulture = zh;
        CultureInfo.DefaultThreadCurrentUICulture = zh;

        // 先定主题，再显示窗口，避免启动时闪一下默认配色。
        ThemeManager.Apply(SettingsService.Current.Theme);

        base.OnStartup(e);
    }

    /// <summary>把 app 清单写到指定目录（默认是自己所在的目录）。</summary>
    private static void ExportManifest(string[] args, int argIndex)
    {
        try
        {
            var dir = argIndex + 1 < args.Length ? args[argIndex + 1] : AppContext.BaseDirectory;
            var manifest = AppManifest.Build(dir, AppVersion.Current.ToString(3));
            manifest.Save(Path.Combine(dir, AppManifest.FileName));
        }
        catch
        {
            // 生成失败就让 CI 失败（退出码非 0）
            Environment.Exit(1);
        }
    }
}
