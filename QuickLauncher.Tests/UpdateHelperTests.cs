using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using QuickLauncher.Wpf.Services;
using Xunit;

namespace QuickLauncher.Tests;

/// <summary>
/// 更新助手：真正覆盖文件的动作都在这里，必须真跑一遍才算数。
///
/// 现在助手不是脚本，而是<b>程序自己</b>（带 --apply-patch 参数再启动一次），
/// 所以这些测试不需要 PowerShell、不需要联网、也不受机器的执行策略影响。
/// </summary>
public sealed class UpdateHelperTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ql-helper-" + Guid.NewGuid().ToString("N"));

    public UpdateHelperTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    [Fact]
    public void The_helper_replaces_files_and_reports_success()
    {
        var source = Path.Combine(_dir, "source");
        var target = Path.Combine(_dir, "target");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(target);

        File.WriteAllText(Path.Combine(source, "app.dll"), "new content");
        File.WriteAllText(Path.Combine(target, "app.dll"), "old content");

        var resultPath = Path.Combine(_dir, "result.txt");

        UpdateRunner.ApplyPatch(source, target, new[] { "app.dll" }, resultPath);

        Assert.Equal("new content", File.ReadAllText(Path.Combine(target, "app.dll")));
        Assert.Equal("ok", File.ReadAllText(resultPath).Trim());

        // 成功后不留中间文件
        Assert.False(File.Exists(Path.Combine(target, "app.dll.qlold")));
        Assert.False(File.Exists(Path.Combine(target, "app.dll.qlnew")));
    }

    [Fact]
    public void The_helper_rolls_back_when_a_file_is_missing()
    {
        var source = Path.Combine(_dir, "source2");
        var target = Path.Combine(_dir, "target2");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(target);

        File.WriteAllText(Path.Combine(source, "app.dll"), "new content");
        File.WriteAllText(Path.Combine(target, "app.dll"), "old content");

        var resultPath = Path.Combine(_dir, "result2.txt");

        // 第二个文件不存在 → 覆盖过程中报错 → 第一个文件要回滚
        var ex = Assert.ThrowsAny<Exception>(() =>
            UpdateRunner.ApplyPatch(source, target, new[] { "app.dll", "missing.dll" }, resultPath));

        Assert.Equal("old content", File.ReadAllText(Path.Combine(target, "app.dll")));
        Assert.StartsWith("failed:", File.ReadAllText(resultPath).Trim());
        Assert.NotNull(ex);
    }

    [Fact]
    public void The_helper_overwrites_a_file_that_is_currently_running()
    {
        // 运行中的 exe/dll 换不了，但可以改名让位（Windows 加载器用 FILE_SHARE_DELETE 打开的）。
        // 这个测试锁住这个前提——将来在别的 Windows 版本上失效时要能第一时间发现。
        var target = Path.Combine(_dir, "target3");
        Directory.CreateDirectory(target);
        var file = Path.Combine(target, "locked.dll");

        File.WriteAllText(file, "old");
        using var handle = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);

        var source = Path.Combine(_dir, "source3");
        Directory.CreateDirectory(source);
        File.WriteAllText(Path.Combine(source, "locked.dll"), "new");

        UpdateRunner.ApplyPatch(source, target, new[] { "locked.dll" }, Path.Combine(_dir, "r3.txt"));

        Assert.Equal("new", File.ReadAllText(file));
    }

    [Fact]
    public void The_production_helper_replaces_files_end_to_end()
    {
        // 走生产入口 UpdateHelper.Schedule()：它启动的是 app 自己的 exe（--apply-patch）。
        // 目标目录末尾带反斜杠（生产环境 AppContext.BaseDirectory 的真实样子）。
        var source = Path.Combine(_dir, "prod-source");
        var target = Path.Combine(_dir, "prod-target");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(target);

        File.WriteAllText(Path.Combine(source, "app.dll"), "new content");
        File.WriteAllText(Path.Combine(target, "app.dll"), "old content");

        var plan = new AppUpdatePlan
        {
            SourceDir = source,
            TargetDir = target + Path.DirectorySeparatorChar,
            Files = new[] { "app.dll" },
            ExePath = "",
            Version = "9.9.9",
        };

        // WaitPid = 0：助手不等任何进程，直接干活。
        // 结果文件写测试自己的临时路径，不能污染生产的 %TEMP%\QuickLauncher\...
        var resultPath = Path.Combine(_dir, "prod-result.txt");
        UpdateHelper.Schedule(plan, 0, resultPath, out _);

        var targetFile = Path.Combine(target, "app.dll");

        // 等结果文件，而不是等目标文件内容：
        // 生产代码是先替换文件、最后才写结果文件（WriteResult 在 ApplyPatch 末尾），
        // 所以“目标文件已经变了”不等于“助手已经做完”。等结果文件才是真正的完成信号。
        // 另外，替换过程中 dst 会短暂不存在（Move(dst,old) 到 Move(staged,dst) 之间），
        // 读它必须包 try/catch。
        string? result = null;
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(resultPath))
            {
                try
                {
                    var text = File.ReadAllText(resultPath).Trim();
                    if (text == "ok" || text.StartsWith("failed", StringComparison.Ordinal))
                    {
                        result = text;
                        break;
                    }
                }
                catch (IOException)
                {
                    // 正在写，等一下
                }
            }
            Thread.Sleep(200);
        }

        Assert.Equal("new content", File.ReadAllText(targetFile));
        Assert.NotNull(result);
        Assert.Equal("ok", result);
    }

    [Fact]
    public void The_helper_mode_is_recognized_by_its_command_line()
    {
        Assert.True(UpdateRunner.IsHelperMode(new[] { "--apply-patch", "--target", "x" }));
        Assert.True(UpdateRunner.IsHelperMode(new[] { "--install-msi", "--msi", "x" }));
        Assert.False(UpdateRunner.IsHelperMode(new[] { "--export-manifest", "x" }));
        Assert.False(UpdateRunner.IsHelperMode(Array.Empty<string>()));
    }

    [Fact]
    public void The_update_api_override_only_accepts_loopback_addresses()
    {
        // 离线测试要用本地服务器，但绝不能让环境变量把更新指向别人的服务器。
        var saved = Environment.GetEnvironmentVariable(UpdateService.UpdateApiOverrideEnv);
        try
        {
            Environment.SetEnvironmentVariable(UpdateService.UpdateApiOverrideEnv, "https://evil.example.com");
            Assert.StartsWith("https://api.github.com", UpdateService.ApiBase);

            Environment.SetEnvironmentVariable(UpdateService.UpdateApiOverrideEnv, "http://127.0.0.1:8123");
            Assert.Equal("http://127.0.0.1:8123/releases/latest", UpdateService.ApiBase);

            Environment.SetEnvironmentVariable(UpdateService.UpdateApiOverrideEnv, "http://localhost:8123");
            Assert.Equal("http://localhost:8123/releases/latest", UpdateService.ApiBase);
        }
        finally
        {
            Environment.SetEnvironmentVariable(UpdateService.UpdateApiOverrideEnv, saved);
        }
    }
}
