using QuickLauncher.Wpf.Services;
using Xunit;

namespace QuickLauncher.Tests;

/// <summary>
/// 启动结果与「启动完成后自动退出」的判定规则。
///
/// 这条规则错了的后果很严重：失败时程序自己关了，用户还不知道出了什么事。
/// </summary>
public sealed class AutoExitTests
{
    [Fact]
    public void Opened_folders_mean_success()
    {
        var result = new LaunchResult { Requested = 2, Opened = 2, Failure = LaunchFailure.None };

        Assert.True(result.Succeeded);
    }

    [Fact]
    public void No_opened_folder_is_not_success()
    {
        var result = new LaunchResult { Requested = 2, Opened = 0, Failure = LaunchFailure.None };

        Assert.False(result.Succeeded);
    }

    [Theory]
    [InlineData(LaunchFailure.NoFolders)]
    [InlineData(LaunchFailure.NoValidFolders)]
    [InlineData(LaunchFailure.WindowNotFound)]
    public void Every_failure_kind_blocks_auto_exit(LaunchFailure failure)
    {
        var result = new LaunchResult { Requested = 1, Opened = 1, Failure = failure };

        Assert.False(result.Succeeded);
        Assert.False(AutoExitPolicy.ShouldExit(true, result));
    }

    [Fact]
    public void Auto_exit_happens_only_when_enabled_and_successful()
    {
        var ok = new LaunchResult { Requested = 1, Opened = 1, Failure = LaunchFailure.None };

        Assert.True(AutoExitPolicy.ShouldExit(true, ok));
        Assert.False(AutoExitPolicy.ShouldExit(false, ok));
        Assert.False(AutoExitPolicy.ShouldExit(true, null));
    }

    [Fact]
    public void Skipped_paths_do_not_prevent_success()
    {
        // 3 个路径，1 个不存在 -> 照样开了窗口，属于成功，可以退出。
        var result = new LaunchResult { Requested = 3, Opened = 2, Skipped = 1, Failure = LaunchFailure.None };

        Assert.True(result.Succeeded);
        Assert.True(AutoExitPolicy.ShouldExit(true, result));
    }
}
