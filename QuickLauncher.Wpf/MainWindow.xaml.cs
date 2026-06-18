using System;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;
using QuickLauncher.Wpf.ViewModels;

namespace QuickLauncher.Wpf;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        LoadIcon();
        Loaded += (_, _) => ((MainViewModel)DataContext).Load();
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
