using System.Globalization;
using System.Windows;
using Application = System.Windows.Application;
using QuickLauncher.Wpf.Services;
using QuickLauncher.Wpf.Theme;

namespace QuickLauncher.Wpf;

public partial class App : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        // 界面统一中文：系统对话框（选择文件夹、MessageBox 的「是/否」）也跟着变中文。
        var zh = new CultureInfo("zh-CN");
        CultureInfo.DefaultThreadCurrentCulture = zh;
        CultureInfo.DefaultThreadCurrentUICulture = zh;

        // 先定主题，再显示窗口，避免启动时闪一下默认配色。
        ThemeManager.Apply(SettingsService.Current.Theme);

        base.OnStartup(e);
    }
}
