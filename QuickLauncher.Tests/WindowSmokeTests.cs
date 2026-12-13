using System;
using System.Threading;
using Xunit;

namespace QuickLauncher.Tests;

/// <summary>
/// Instantiates the real WPF window. The XAML loader creates the view model
/// by reflection, so a constructor change that breaks XAML instantiation only
/// shows up at runtime - this test catches that at build time instead.
/// </summary>
public sealed class WindowSmokeTests
{
    [Fact]
    public void MainWindow_can_be_created_by_the_xaml_loader()
    {
        Exception? failure = null;

        var thread = new Thread(() =>
        {
            try
            {
                var app = new System.Windows.Application();
                var window = new QuickLauncher.Wpf.MainWindow();
                window.Close();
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
                "The main window could not be created: " + failure);
    }
}
