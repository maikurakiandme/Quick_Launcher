using System.Windows;
using QuickLauncher.Wpf.Services;
using QuickLauncher.Wpf.Theme;

namespace QuickLauncher.Wpf.Views;

public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();
        SourceInitialized += OnSourceInitialized;
        ThemeManager.ThemeChanged += OnThemeChanged;
        Closed += (_, _) => ThemeManager.ThemeChanged -= OnThemeChanged;
    }

    private void OnSourceInitialized(object? sender, EventArgs e)
    {
        ApplyWindowChrome();
    }

    private void OnThemeChanged(object? sender, EventArgs e)
    {
        ApplyWindowChrome();
    }

    /// <summary>圆角 + 深色标题栏（背景用 Fluent 分层纯色，原因见 DwmHelper 注释）。</summary>
    private void ApplyWindowChrome()
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;
        if (hwnd == System.IntPtr.Zero) return;

        DwmHelper.TrySetRoundedCorners(hwnd);
        DwmHelper.TrySetDarkTitleBar(hwnd, ThemeManager.IsDark);

        Background = (System.Windows.Media.Brush?)FindResource("ApplicationBackgroundBrush");
    }

    private void OnCloseClick(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
