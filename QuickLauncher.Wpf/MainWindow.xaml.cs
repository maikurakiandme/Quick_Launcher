using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using QuickLauncher.Wpf.Localization;
using QuickLauncher.Wpf.Models;
using QuickLauncher.Wpf.Services;
using QuickLauncher.Wpf.Theme;
using QuickLauncher.Wpf.ViewModels;
using QuickLauncher.Wpf.Views;
using Application = System.Windows.Application;
// 这个工程同时引用了 WinForms，Point / MouseEventArgs / DragEventArgs 都有歧义——用别名钉死。
using Point = System.Windows.Point;
using MouseEventArgs = System.Windows.Input.MouseEventArgs;
using DragEventArgs = System.Windows.DragEventArgs;
using DataObject = System.Windows.DataObject;
using DragDropEffects = System.Windows.DragDropEffects;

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

    // =====================================================================
    // 文件夹列表：拖动排序 + 双击更换路径
    //
    // 拖动排序的分工：
    //   窗口层（这里）负责鼠标手势与插入位置指示线；
    //   ViewModel（MainViewModel.ReorderFolder）负责真正的集合重排。
    // 指示线是「插入点」提示：拖到哪条线就插在哪。
    // =====================================================================

    /// <summary>按下的条目（还没开始拖，只是候选）。</summary>
    private FolderItem? _dragCandidate;

    /// <summary>按下时的位置，用来判断是否已经拖过了阈值。</summary>
    private Point _dragOrigin;

    /// <summary>正在拖动中（DoDragDrop 会阻塞，这里用它防止重入）。</summary>
    private bool _dragging;

    /// <summary>当前插入点（按列表下标算，含被拖动的条目自己）。-1 = 无。</summary>
    private int _dropInsertIndex = -1;

    /// <summary>鼠标按下：记下起点和按住的条目。</summary>
    private void OnGridPreviewMouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        _dragCandidate = FindItemAt(e.OriginalSource as DependencyObject);
        _dragOrigin = e.GetPosition(Grid);
        _dragging = false;
    }

    /// <summary>按住并移动超过系统阈值 → 正式进入拖动。</summary>
    private void OnGridPreviewMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            if (!_dragging) _dragCandidate = null;
            return;
        }
        if (_dragging || _dragCandidate is null) return;

        var pos = e.GetPosition(Grid);
        bool moved = Math.Abs(pos.X - _dragOrigin.X) >= SystemParameters.MinimumHorizontalDragDistance
                  || Math.Abs(pos.Y - _dragOrigin.Y) >= SystemParameters.MinimumVerticalDragDistance;
        if (!moved) return;

        var item = _dragCandidate;
        _dragging = true;
        try
        {
            DragDrop.DoDragDrop(Grid, new DataObject(typeof(FolderItem), item), DragDropEffects.Move);
        }
        finally
        {
            _dragging = false;
            _dragCandidate = null;
            _dropInsertIndex = -1;
            DropIndicator.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>拖动经过列表：算出插入位置并显示指示线。</summary>
    private void OnGridDragOver(object sender, DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(FolderItem)))
        {
            e.Effects = DragDropEffects.None;
            return;
        }
        e.Effects = DragDropEffects.Move;
        e.Handled = true;
        UpdateDropIndicator(e.GetPosition(Grid));
    }

    private void OnGridDragLeave(object sender, DragEventArgs e)
    {
        DropIndicator.Visibility = Visibility.Collapsed;
    }

    /// <summary>放手：把条目挪到插入点。</summary>
    private void OnGridDrop(object sender, DragEventArgs e)
    {
        DropIndicator.Visibility = Visibility.Collapsed;
        if (!e.Data.GetDataPresent(typeof(FolderItem))) return;

        if (DataContext is MainViewModel vm && _dropInsertIndex >= 0)
        {
            var item = e.Data.GetData(typeof(FolderItem)) as FolderItem;
            vm.ReorderFolder(item, _dropInsertIndex);
        }
        _dropInsertIndex = -1;
        e.Handled = true;
    }

    /// <summary>双击条目：重新选一个文件夹路径。</summary>
    private void OnGridMouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        var item = FindItemAt(e.OriginalSource as DependencyObject);
        if (item == null) return;
        e.Handled = true;

        var dlg = new OpenFolderDialog { Title = Strings.DlgChangeFolderTitle };
        try
        {
            // 预选当前路径，用户能直接在它的上级/子级里挑。
            if (Directory.Exists(item.Path))
                dlg.FolderName = item.Path;
        }
        catch
        {
            // 路径不可用（比如网络盘）就忽略，弹窗照常打开。
        }

        if (dlg.ShowDialog(this) == true && DataContext is MainViewModel vm)
            vm.ChangeFolderPath(item, dlg.FolderName);
    }

    /// <summary>算出插入点，并更新指示线的位置。</summary>
    private void UpdateDropIndicator(Point pos)
    {
        int count = Grid.Items.Count;
        if (count == 0)
        {
            DropIndicator.Visibility = Visibility.Collapsed;
            return;
        }

        int insertIndex;
        double lineY;

        var row = RowAt(pos);
        if (row != null)
        {
            // 指针在某一行上：上半部分 = 插到它前面，下半部分 = 插到它后面。
            int idx = Grid.Items.IndexOf(row.Item);
            double top = TopOf(row);
            double bottom = top + row.ActualHeight;
            bool after = pos.Y > (top + bottom) / 2;
            insertIndex = idx + (after ? 1 : 0);
            lineY = after ? bottom : top;
        }
        else
        {
            // 指针不在任何一行上：可能在表头（插到最前）或下方空白（追加到末尾）。
            if (!TryGetRealizedRange(out int firstIndex, out DataGridRow? firstRow,
                                     out int lastIndex, out DataGridRow? lastRow))
            {
                DropIndicator.Visibility = Visibility.Collapsed;
                return;
            }
            double firstTop = TopOf(firstRow!);
            double lastBottom = TopOf(lastRow!) + lastRow!.ActualHeight;
            if (pos.Y < firstTop)
            {
                insertIndex = firstIndex;
                lineY = firstTop;
            }
            else
            {
                insertIndex = lastIndex + 1;
                lineY = lastBottom;
            }
        }

        _dropInsertIndex = insertIndex;
        ShowDropIndicator(lineY);
    }

    /// <summary>把指示线放到指定高度（坐标是 DataGrid 坐标系）。</summary>
    private void ShowDropIndicator(double lineY)
    {
        try
        {
            var p = Grid.TransformToAncestor(CardGrid).Transform(new Point(0, lineY));
            DropIndicator.Margin = new Thickness(0, p.Y, 0, 0);
            DropIndicator.Visibility = Visibility.Visible;
        }
        catch
        {
            DropIndicator.Visibility = Visibility.Collapsed;
        }
    }

    /// <summary>找到指针所在的那一行。</summary>
    private DataGridRow? RowAt(Point pos)
    {
        var hit = Grid.InputHitTest(pos) as DependencyObject;
        while (hit != null)
        {
            if (hit is DataGridRow row) return row;
            hit = VisualTreeHelper.GetParent(hit);
        }
        return null;
    }

    /// <summary>取某个下标对应的行容器（没生成就返回 null）。</summary>
    private DataGridRow? RowAtIndex(int index)
    {
        if (index < 0 || index >= Grid.Items.Count) return null;
        var generator = Grid.ItemContainerGenerator;
        return generator.ContainerFromIndex(index) as DataGridRow
            ?? generator.ContainerFromItem(Grid.Items[index]) as DataGridRow;
    }

    /// <summary>
    /// 找出已经生成（可见）的第一行和最后一行。
    /// 列表滚动过时，行容器只覆盖可见范围——指示线要按可见范围算。
    /// </summary>
    private bool TryGetRealizedRange(out int firstIndex, out DataGridRow? firstRow,
                                     out int lastIndex, out DataGridRow? lastRow)
    {
        firstIndex = -1; firstRow = null;
        lastIndex = -1; lastRow = null;

        for (int i = 0; i < Grid.Items.Count; i++)
        {
            if (RowAtIndex(i) is DataGridRow r)
            {
                if (firstRow == null) { firstIndex = i; firstRow = r; }
                lastIndex = i; lastRow = r;
            }
        }
        return firstRow != null;
    }

    /// <summary>某一行顶边在 DataGrid 坐标系里的 y。</summary>
    private double TopOf(DataGridRow row)
    {
        try
        {
            var t = row.TransformToAncestor(Grid);
            return t?.Transform(new Point(0, 0)).Y ?? 0;
        }
        catch
        {
            return 0;
        }
    }

    /// <summary>从命中的元素往上找，找到它所在的行对应的数据条目。</summary>
    private static FolderItem? FindItemAt(DependencyObject? source)
    {
        while (source != null)
        {
            if (source is DataGridRow row) return row.Item as FolderItem;
            source = VisualTreeHelper.GetParent(source);
        }
        return null;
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
