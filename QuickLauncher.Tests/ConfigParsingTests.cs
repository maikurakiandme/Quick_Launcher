using System.IO;
using QuickLauncher.Wpf.ViewModels;
using Xunit;

namespace QuickLauncher.Tests;

/// <summary>Config parsing: the two schemas and both entry shapes must work.</summary>
public sealed class ConfigParsingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ql-tests-" + Guid.NewGuid().ToString("N"));

    public ConfigParsingTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    private MainViewModel LoadFrom(string json, string fileName = "folders.json")
    {
        var path = Path.Combine(_dir, fileName);
        File.WriteAllText(path, json);
        var vm = new MainViewModel(path);
        vm.Load();
        return vm;
    }

    [Fact]
    public void Reads_v2_plain_strings()
    {
        var vm = LoadFrom("""{ "folders": ["C:\\a", "C:\\b"] }""");
        Assert.Single(vm.Groups);
        Assert.Equal(2, vm.ActiveGroup!.Folders.Count);
        Assert.Equal("C:\\a", vm.ActiveGroup.Folders[0].Path);
    }

    [Fact]
    public void Reads_v2_objects()
    {
        var vm = LoadFrom("""{ "folders": [{ "path": "C:\\a" }, { "path": "C:\\b" }] }""");
        Assert.Single(vm.Groups);
        Assert.Equal(2, vm.ActiveGroup!.Folders.Count);
    }

    [Fact]
    public void Reads_v3_objects()
    {
        var vm = LoadFrom("""
        {
          "groups": [
            { "name": "work", "folders": [{ "path": "D:\\work" }] },
            { "name": "home", "folders": [{ "path": "D:\\home" }] }
          ],
          "activeGroup": "home"
        }
        """);
        Assert.Equal(2, vm.Groups.Count);
        Assert.Equal("home", vm.ActiveGroup!.Name);
        Assert.Equal("D:\\home", vm.ActiveGroup.Folders[0].Path);
    }

    [Fact]
    public void Reads_v3_with_plain_strings()
    {
        // Hand-edited files often use the string form inside v3 groups.
        var vm = LoadFrom("""
        { "groups": [ { "name": "g", "folders": ["C:\\a", "C:\\b"] } ], "activeGroup": "g" }
        """);
        Assert.Equal(2, vm.ActiveGroup!.Folders.Count);
        Assert.Equal("C:\\a", vm.ActiveGroup.Folders[0].Path);
    }

    [Fact]
    public void Reads_mixed_entry_shapes()
    {
        var vm = LoadFrom("""
        { "groups": [ { "name": "g", "folders": ["C:\\a", { "path": "C:\\b" }] } ], "activeGroup": "g" }
        """);
        Assert.Equal(2, vm.ActiveGroup!.Folders.Count);
    }

    [Fact]
    public void Falls_back_to_first_group_when_active_group_is_unknown()
    {
        var vm = LoadFrom("""
        { "groups": [ { "name": "one", "folders": [{ "path": "C:\\a" }] } ], "activeGroup": "missing" }
        """);
        Assert.Equal("one", vm.ActiveGroup!.Name);
    }

    [Fact]
    public void Reports_error_instead_of_throwing_on_broken_json()
    {
        var vm = LoadFrom("{ this is not json ");
        Assert.Contains("读取失败", vm.Status);
    }

    [Fact]
    public void Loading_the_config_does_not_pop_up_a_status_toast()
    {
        // 回归：加载完配置不应该弹出提示条（「已加载 N 个分组」这种日常状态不打扰用户）
        var vm = LoadFrom("""{ "groups": [ { "name": "g", "folders": [{ "path": "C:\\a" }] } ], "activeGroup": "g" }""");
        Assert.Equal(System.Windows.Visibility.Collapsed, vm.StatusVisibility);
    }

    [Fact]
    public void Keeps_duplicate_paths_in_a_group()
    {
        // 同一分组里允许重复路径：同一个目录开多个标签是合法用法，不能去重。
        var vm = LoadFrom("""
        {
          "groups": [
            { "name": "g", "folders": [
              { "path": "C:\\a" },
              { "path": "C:\\a" },
              { "path": "C:\\b" }
            ] }
          ],
          "activeGroup": "g"
        }
        """);

        Assert.Equal(3, vm.ActiveGroup!.Folders.Count);
        Assert.Equal("C:\\a", vm.ActiveGroup.Folders[0].Path);
        Assert.Equal("C:\\a", vm.ActiveGroup.Folders[1].Path);
        Assert.Equal(3, vm.Folders.Count);
    }

    [Fact]
    public void Duplicate_paths_survive_a_save_round_trip()
    {
        var config = Path.Combine(_dir, "folders.json");
        File.WriteAllText(config, """{ "folders": ["C:\\a", "C:\\a"] }""");

        var vm = new MainViewModel(config);
        vm.Load();
        vm.Save();

        var reloaded = new MainViewModel(config);
        reloaded.Load();

        Assert.Equal(2, reloaded.ActiveGroup!.Folders.Count);
        Assert.Equal(reloaded.ActiveGroup.Folders[0].Path, reloaded.ActiveGroup.Folders[1].Path);
    }
}
