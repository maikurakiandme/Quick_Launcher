using System;
using System.Threading;
using System.Windows;
using Xunit;

namespace QuickLauncher.Tests;

/// <summary>
/// Instantiates the real WPF windows and forces a layout pass.
///
/// Two things only blow up at runtime, not at compile time:
/// 1. the XAML loader creating the view model by reflection;
/// 2. control templates referencing a brush that does not exist
///    (a wrong DynamicResource key renders as an unhandled exception
///    the first time the template is applied - which is during layout).
///
/// So the windows are measured and arranged here, exactly like the app does.
/// </summary>
public sealed class WindowSmokeTests
{
    [Fact]
    public void Windows_can_be_created_and_laid_out()
    {
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            try
            {
                var app = new System.Windows.Application();

                // 主题字典是运行时插入的（App.OnStartup 里做的事），测试里要补上，
                // 否则模板里的 DynamicResource 找不到画刷。
                QuickLauncher.Wpf.Theme.ThemeManager.Apply(QuickLauncher.Wpf.Models.AppTheme.Light);

                var main = new QuickLauncher.Wpf.MainWindow();
                Layout(main);
                main.Close();

                var settings = new QuickLauncher.Wpf.Views.SettingsWindow();
                Layout(settings);
                settings.Close();
            }
            catch (Exception ex)
            {
                failure = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        if (failure is not null)
            throw new Xunit.Sdk.XunitException(
                "A window could not be created or laid out: " + failure);
    }

    private static void Layout(Window window)
    {
        window.Measure(new Size(900, 700));
        window.Arrange(new Rect(0, 0, 900, 700));
        window.UpdateLayout();
    }
}
