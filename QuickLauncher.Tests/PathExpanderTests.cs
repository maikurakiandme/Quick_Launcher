using System.IO;
using QuickLauncher.Wpf.Services;
using Xunit;

namespace QuickLauncher.Tests;

/// <summary>
/// 路径展开规则：%USERPROFILE% 变量 + 老模板里的 YourName 占位符。
/// 写死占位路径会让用户以为软件坏了，必须能变成当前用户的真实路径。
/// </summary>
public sealed class PathExpanderTests
{
    [Fact]
    public void Expands_environment_variables()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.NotEmpty(profile);

        var expanded = PathExpander.Expand("%USERPROFILE%\\Desktop");

        Assert.Equal(Path.Combine(profile, "Desktop"), expanded);
        Assert.DoesNotContain("%", expanded);
    }

    [Fact]
    public void Expands_legacy_YourName_placeholder()
    {
        var profile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        Assert.NotEmpty(profile);

        var expanded = PathExpander.Expand("C:\\Users\\YourName\\Documents");

        Assert.Equal(Path.Combine(profile, "Documents"), expanded);
        Assert.DoesNotContain("YourName", expanded);
    }

    [Fact]
    public void Leaves_normal_paths_untouched()
    {
        Assert.Equal(@"D:\work\project", PathExpander.Expand(@"D:\work\project"));
    }

    [Fact]
    public void Handles_empty_input()
    {
        Assert.Equal("", PathExpander.Expand(null));
        Assert.Equal("", PathExpander.Expand("   "));
    }

    [Fact]
    public void Shipped_template_uses_variables_not_placeholders()
    {
        var template = Path.Combine(RepoRoot(), "folders.example.json");
        Assert.True(File.Exists(template), "folders.example.json not found: " + template);

        var json = File.ReadAllText(template);

        Assert.DoesNotContain("YourName", json);
        Assert.Contains("%USERPROFILE%", json);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "folders.example.json")))
            dir = dir.Parent;
        Assert.NotNull(dir);
        return dir!.FullName;
    }
}
