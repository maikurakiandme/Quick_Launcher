using System.IO;
using QuickLauncher.Wpf.ViewModels;
using Xunit;

namespace QuickLauncher.Tests;

/// <summary>Saving must never lose or corrupt the user's configuration.</summary>
public sealed class SaveTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ql-save-" + Guid.NewGuid().ToString("N"));

    public SaveTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void Never_overwrites_the_shipped_sample()
    {
        var example = Path.Combine(_dir, "folders.example.json");
        var original = """{ "groups": [ { "name": "sample", "folders": [{ "path": "C:\\sample" }] } ], "activeGroup": "sample" }""";
        File.WriteAllText(example, original);

        var vm = new MainViewModel(example);
        vm.Load();
        vm.Save();

        Assert.Equal(original, File.ReadAllText(example));
        Assert.True(File.Exists(Path.Combine(_dir, "folders.json")));
    }

    [Fact]
    public void Writes_lowercase_keys_and_object_entries()
    {
        var config = Path.Combine(_dir, "folders.json");
        File.WriteAllText(config, """{ "folders": ["C:\\a"] }""");

        var vm = new MainViewModel(config);
        vm.Load();
        vm.Save();

        var saved = File.ReadAllText(config);
        Assert.Contains("\"groups\"", saved);
        Assert.Contains("\"activeGroup\"", saved);
        Assert.Contains("\"name\"", saved);
        Assert.Contains("\"path\"", saved);
    }

    [Fact]
    public void Writes_real_chinese_characters_not_unicode_escapes()
    {
        var config = Path.Combine(_dir, "folders.json");
        File.WriteAllText(config, """{ "folders": ["C:\\a"] }""");

        var vm = new MainViewModel(config);
        vm.Load();
        vm.ActiveGroup!.Name = "工作";
        vm.Save();

        var saved = File.ReadAllText(config);
        Assert.Contains("工作", saved);
        Assert.DoesNotContain("\\u", saved);
    }

    [Fact]
    public void Keeps_a_backup_of_the_previous_config()
    {
        var config = Path.Combine(_dir, "folders.json");
        File.WriteAllText(config, """{ "folders": ["C:\\first"] }""");

        var vm = new MainViewModel(config);
        vm.Load();
        vm.ActiveGroup!.Folders.Add(new QuickLauncher.Wpf.Models.FolderItem { Path = "C:\\second" });
        vm.Save();

        var backup = Path.Combine(_dir, "folders.json.bak");
        Assert.True(File.Exists(backup));
        // The backup holds the previous version (JSON escapes the backslash).
        Assert.Contains("first", File.ReadAllText(backup));
        Assert.Contains("second", File.ReadAllText(config));
    }

    [Fact]
    public void Resolves_config_next_to_the_exe_first()
    {
        var baseDir = Path.Combine(_dir, "app");
        var parentDir = Path.Combine(_dir, "root");
        Directory.CreateDirectory(baseDir);
        Directory.CreateDirectory(parentDir);

        var local = Path.Combine(baseDir, "folders.json");
        var parent = Path.Combine(parentDir, "folders.json");
        File.WriteAllText(local, "{}");
        File.WriteAllText(parent, "{}");

        Assert.Equal(local, MainViewModel.ResolveConfigPath(baseDir));
    }

    [Fact]
    public void Falls_back_to_the_sample_when_no_user_config_exists()
    {
        var baseDir = Path.Combine(_dir, "app");
        Directory.CreateDirectory(baseDir);
        // The sample lives in an ancestor directory of the exe folder.
        File.WriteAllText(Path.Combine(_dir, "folders.example.json"), "{}");

        var resolved = MainViewModel.ResolveConfigPath(baseDir);
        Assert.Equal(Path.Combine(_dir, "folders.example.json"), resolved);
    }
}
