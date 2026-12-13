using System;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media.Imaging;
using QuickLauncher.Wpf.Localization;
using QuickLauncher.Wpf.Services;
using QuickLauncher.Wpf.Theme;
using QuickLauncher.Wpf.ViewModels;
using QuickLauncher.Wpf.Views;
using Application = System.Windows.Application;

namespace QuickLauncher.Wpf;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        LoadIcon();

        SourceInitialized += OnSourceInitialized;
        ThemeManager.ThemeChanged += OnThemeChanged;
        Loaded += OnLoaded;

        // 启动完成后自动退出（设置里可选）：ViewModel 只发信号，关窗口是窗口层的事。
        if (DataContext is MainViewModel vm)
            vm.AutoExitRequested += OnAutoExitRequested;
    }

    /// <summary>自动退出的信号：直接关掉整个应用。</summary>
    private void OnAutoExitRequested() => Application.Current.Shutdown();

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        // 清掉上次更新失败留下的临时文件（可能有好几十 MB）
        UpdateHelper.CleanupStaleTempFiles();

        var vm = (MainViewModel)DataContext;
        vm.Load();

        // 设置里勾了「启动时自动打开上次分组」就立刻执行一次。
        if (SettingsService.Current.AutoLaunchOnStartup)
            vm.AutoLaunchActiveGroup();

        ShowUpdateResult(vm);
    }

    /// <summary>
    /// 显示上一次更新的结果（助手进程写的）。
    /// 成功就清掉结果文件，失败把原因告诉用户。
    /// </summary>
    private void ShowUpdateResult(MainViewModel vm)
    {
        // 助手留下的旧文件（.qlold）这时已经不被占用，可以删了。
        UpdateRunner.CleanupLeftovers(UpdateHelper.ResultPath);

        var result = UpdateHelper.ReadResult(UpdateHelper.ResultPath);
        if (string.IsNullOrEmpty(result)) return;

        // 结果文件改名保留（.last.txt），下次出问题还能查
        try { File.Move(UpdateHelper.ResultPath, UpdateHelper.LastResultPath, overwrite: true); } catch { /* best effort */ }

        if (result.StartsWith("failed", StringComparison.OrdinalIgnoreCase))
        {
            var reason = result["failed:".Length..].Trim();
            vm.Notify(Strings.Fmt(Strings.UpdateResultFailed, reason), sticky: true);
        }
        else
        {
            vm.Notify(Strings.UpdateResultOk);
        }
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        ApplyWindowChrome();
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        ApplyWindowChrome();
    }

    /// <summary>
    /// 把窗口装饰成 Windows 11 的样子：圆角 + 沉浸式深色标题栏。
    /// 背景用 Fluent 分层纯色（原因见 DwmHelper 的注释）。
    /// </summary>
    private void ApplyWindowChrome()
    {
        var hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;

        DwmHelper.TrySetRoundedCorners(hwnd);
        DwmHelper.TrySetDarkTitleBar(hwnd, ThemeManager.IsDark);

        Background = (System.Windows.Media.Brush?)FindResource("ApplicationBackgroundBrush");
    }

    private void OnSettingsClick(object sender, RoutedEventArgs e)
    {
        var win = new SettingsWindow { Owner = this };
        win.ShowDialog();
    }

    private void LoadIcon()
    {
        try
        {
            var iconPath = Path.Combine(AppContext.BaseDirectory, "app.ico");
            if (!File.Exists(iconPath)) return;
            using var stream = new FileStream(iconPath, FileMode.Open, FileAccess.Read, FileShare.Read);
            // BitmapFrame.Create handles .ico multi-size natively
            Icon = BitmapFrame.Create(stream, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        }
        catch
        {
            // No icon -> window uses default; non-fatal
        }
    }
}
