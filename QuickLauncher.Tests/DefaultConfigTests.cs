using System.IO;
using QuickLauncher.Wpf.Localization;
using QuickLauncher.Wpf.ViewModels;
using Xunit;

namespace QuickLauncher.Tests;

/// <summary>
/// 默认配置与分组策略：
/// 1. 没有配置文件时，按当前用户的真实目录生成默认分组（不能出现 YourName 这种死路径）；
/// 2. 默认分组不允许重命名。
/// </summary>
public sealed class DefaultConfigTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ql-tests-" + Guid.NewGuid().ToString("N"));

    public DefaultConfigTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void Missing_config_seeds_a_default_group_with_real_paths()
    {
        var missing = Path.Combine(_dir, "folders.json");
        var vm = new MainViewModel(missing);
        vm.Load();

        Assert.Single(vm.Groups);
        Assert.Equal(Strings.DefaultGroupName, vm.Groups[0].Name);
        Assert.NotNull(vm.ActiveGroup);

        foreach (var folder in vm.ActiveGroup!.Folders)
        {
            Assert.DoesNotContain("YourName", folder.Path);
            Assert.True(Directory.Exists(folder.Path), "seeded path does not exist: " + folder.Path);
        }
    }

    [Fact]
    public void Default_group_cannot_be_renamed()
    {
        var missing = Path.Combine(_dir, "folders.json");
        var vm = new MainViewModel(missing);
        vm.Load();

        Assert.False(vm.CanRenameGroup);
        Assert.False(vm.RenameGroupCommand.CanExecute(null));
    }

    [Fact]
    public void Other_groups_can_be_renamed()
    {
        var path = Path.Combine(_dir, "folders.json");
        File.WriteAllText(path, """
        {
          "groups": [
            { "name": "默认", "folders": [] },
            { "name": "工作", "folders": [] }
          ],
          "activeGroup": "工作"
        }
        """);

        var vm = new MainViewModel(path);
        vm.Load();

        Assert.True(vm.CanRenameGroup);
        Assert.True(vm.RenameGroupCommand.CanExecute(null));
    }

    [Fact]
    public void Template_paths_are_expanded_when_loading()
    {
        var path = Path.Combine(_dir, "folders.example.json");
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        File.WriteAllText(path, """
        {
          "groups": [
            { "name": "默认", "folders": [ { "path": "%USERPROFILE%\\Desktop" } ] }
          ],
          "activeGroup": "默认"
        }
        """);

        var vm = new MainViewModel(path);
        vm.Load();

        var folder = Assert.Single(vm.ActiveGroup!.Folders);
        Assert.Equal(Path.Combine(profile, "Desktop"), folder.Path);
        Assert.DoesNotContain("%", folder.Path);
    }
}
