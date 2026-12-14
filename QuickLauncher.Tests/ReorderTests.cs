using System.IO;
using QuickLauncher.Wpf.Models;
using QuickLauncher.Wpf.ViewModels;
using Xunit;

namespace QuickLauncher.Tests;

/// <summary>
/// 拖动排序 + 双击换路径的行为。
///
/// 这两个功能的「动作」都在 ViewModel 里（窗口层只负责鼠标手势），
/// 所以能直接测，不用模拟鼠标。
/// </summary>
public sealed class ReorderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ql-reorder-" + Guid.NewGuid().ToString("N"));

    public ReorderTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private MainViewModel LoadWith(params string[] paths)
    {
        var config = Path.Combine(_dir, "folders.json");
        var entries = string.Join(",", paths.Select(p => "{\"path\":\"" + p.Replace("\\", "\\\\") + "\"}"));
        File.WriteAllText(config, "{\"groups\":[{\"name\":\"g\",\"folders\":[" + entries + "]}],\"activeGroup\":\"g\"}");

        var vm = new MainViewModel(config);
        vm.Load();
        return vm;
    }

    [Fact]
    public void Dragging_the_first_item_to_the_end_puts_it_last()
    {
        var vm = LoadWith("C:\\a", "C:\\b", "C:\\c");
        var first = vm.ActiveGroup!.Folders[0];

        // 插到列表末尾（插入点 = 3，含被拖动的自己）
        Assert.True(vm.ReorderFolder(first, 3));

        Assert.Equal(new[] { "C:\\b", "C:\\c", "C:\\a" }, vm.ActiveGroup!.Folders.Select(f => f.Path));
        // 列表（DataGrid 绑的代理）也要同步
        Assert.Equal(new[] { "C:\\b", "C:\\c", "C:\\a" }, vm.Folders.Select(f => f.Path));
    }

    [Fact]
    public void Dragging_down_by_one_swaps_with_the_next_item()
    {
        var vm = LoadWith("C:\\a", "C:\\b", "C:\\c");
        var first = vm.ActiveGroup!.Folders[0];

        // 拖到第 1 项之后 → 插入点 = 2
        Assert.True(vm.ReorderFolder(first, 2));

        Assert.Equal(new[] { "C:\\b", "C:\\a", "C:\\c" }, vm.ActiveGroup!.Folders.Select(f => f.Path));
    }

    [Fact]
    public void Dragging_up_by_one_swaps_with_the_previous_item()
    {
        var vm = LoadWith("C:\\a", "C:\\b", "C:\\c");
        var second = vm.ActiveGroup!.Folders[1];

        // 拖到第 0 项之前 → 插入点 = 0
        Assert.True(vm.ReorderFolder(second, 0));

        Assert.Equal(new[] { "C:\\b", "C:\\a", "C:\\c" }, vm.ActiveGroup!.Folders.Select(f => f.Path));
    }

    [Fact]
    public void Dropping_where_it_already_is_changes_nothing()
    {
        var vm = LoadWith("C:\\a", "C:\\b", "C:\\c");
        var second = vm.ActiveGroup!.Folders[1];

        // 插到自己前面 / 后面，都是原地不动
        Assert.False(vm.ReorderFolder(second, 1));
        Assert.False(vm.ReorderFolder(second, 2));

        Assert.Equal(new[] { "C:\\a", "C:\\b", "C:\\c" }, vm.ActiveGroup!.Folders.Select(f => f.Path));
    }

    [Fact]
    public void Reordering_keeps_the_item_selected()
    {
        var vm = LoadWith("C:\\a", "C:\\b");
        var first = vm.ActiveGroup!.Folders[0];

        vm.ReorderFolder(first, 2);

        Assert.Same(first, vm.SelectedFolder);
    }

    [Fact]
    public void Changing_the_path_updates_the_group_entry()
    {
        var vm = LoadWith("C:\\a", "C:\\b");
        var item = vm.ActiveGroup!.Folders[0];

        Assert.True(vm.ChangeFolderPath(item, "D:\\new"));

        Assert.Equal("D:\\new", item.Path);
        Assert.Equal("D:\\new", vm.ActiveGroup!.Folders[0].Path);
        Assert.Equal("D:\\new", vm.Folders[0].Path);
    }

    [Fact]
    public void Changing_to_the_same_path_is_a_no_op()
    {
        var vm = LoadWith("C:\\a");
        var item = vm.ActiveGroup!.Folders[0];

        Assert.False(vm.ChangeFolderPath(item, "C:\\a"));
        Assert.False(vm.ChangeFolderPath(item, "   "));
        Assert.Equal("C:\\a", item.Path);
    }

    [Fact]
    public void The_new_order_and_path_survive_a_save_and_reload()
    {
        var config = Path.Combine(_dir, "folders.json");
        var vm = LoadWith("C:\\a", "C:\\b", "C:\\c");
        var first = vm.ActiveGroup!.Folders[0];

        vm.ReorderFolder(first, 3);
        vm.ChangeFolderPath(first, "D:\\new");
        vm.Save();

        var reloaded = new MainViewModel(config);
        reloaded.Load();
        Assert.Equal(new[] { "C:\\b", "C:\\c", "D:\\new" }, reloaded.ActiveGroup!.Folders.Select(f => f.Path));
    }
}
