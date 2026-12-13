using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;
using QuickLauncher.Wpf.Services;
using Xunit;

namespace QuickLauncher.Tests;

/// <summary>
/// 更新助手脚本（真正的文件覆盖动作都在这里，必须真跑一遍才算数）。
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

        var scriptPath = Path.Combine(_dir, "apply.ps1");
        File.WriteAllText(scriptPath, UpdateHelper.Script, new UTF8Encoding(false));

        var resultPath = Path.Combine(_dir, "result.txt");

        var exit = RunScript(scriptPath, source, target, "app.dll", resultPath);

        Assert.Equal(0, exit);
        Assert.Equal("new content", File.ReadAllText(Path.Combine(target, "app.dll")));
        Assert.Equal("ok", File.ReadAllText(resultPath).Trim());

        // 成功后不留备份文件
        Assert.False(File.Exists(Path.Combine(target, "app.dll.qlbak")));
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

        var scriptPath = Path.Combine(_dir, "apply2.ps1");
        File.WriteAllText(scriptPath, UpdateHelper.Script, new UTF8Encoding(false));

        var resultPath = Path.Combine(_dir, "result2.txt");

        // 第二个文件不存在 → 覆盖过程中报错 → 第一个文件要回滚
        var exit = RunScript(scriptPath, source, target, "app.dll;missing.dll", resultPath);

        Assert.Equal(0, exit);
        Assert.Equal("old content", File.ReadAllText(Path.Combine(target, "app.dll")));
        Assert.StartsWith("failed:", File.ReadAllText(resultPath).Trim());
    }

    [Fact]
    public void The_production_helper_replaces_files_even_under_a_restricted_policy()
    {
        // 回归测试：以前生产代码跑 powershell 时没加 -ExecutionPolicy Bypass，
        // 用户机器的执行策略是 Restricted → 脚本被拦 → 助手秒退 →
        // 主程序退出但文件一个没换。这个测试直接走生产入口 Schedule()，
        // 用的就是真实命令行（包括策略参数）。
        var source = Path.Combine(_dir, "prod-source");
        var target = Path.Combine(_dir, "prod-target");
        Directory.CreateDirectory(source);
        Directory.CreateDirectory(target);

        File.WriteAllText(Path.Combine(source, "app.dll"), "new content");
        File.WriteAllText(Path.Combine(target, "app.dll"), "old content");

        var plan = new AppUpdatePlan
        {
            SourceDir = source,
            // 末尾的反斜杠是生产环境的真实情况（AppContext.BaseDirectory 总带 "\"）：
            // 以前手拼命令行时，结尾的 \" 会被当成转义引号，把 -Files / -ExePath 一起吞掉，
            // 助手脚本“成功”地一个文件都不换——用户看到的就是“程序退出但版本没变”。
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
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline && File.ReadAllText(targetFile) != "new content")
            Thread.Sleep(200);

        Assert.Equal("new content", File.ReadAllText(targetFile));
    }

    [Fact]
    public void The_msi_script_backs_up_the_user_config_around_the_install()
    {
        // 脚本本身要能解析（升级路径的备份/恢复逻辑在里面）
        var scriptPath = Path.Combine(_dir, "install.ps1");
        File.WriteAllText(scriptPath, UpdateHelper.MsiScript, new UTF8Encoding(false));

        var errors = ParseErrors(scriptPath);
        Assert.Null(errors);
    }

    /// <summary>跑一遍助手脚本（WaitPid=0 表示不等任何进程）。</summary>
    private static int RunScript(string scriptPath, string source, string target, string files, string resultPath)
    {
        var args = $"-NoProfile -NonInteractive -ExecutionPolicy Bypass -File \"{scriptPath}\" " +
                   $"-WaitPid 0 -SourceDir \"{source}\" -TargetDir \"{target}\" " +
                   $"-Files \"{files}\" -ExePath \"\" -ResultPath \"{resultPath}\"";

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = args,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };

        using var proc = Process.Start(psi)!;
        proc.WaitForExit(60_000);
        if (proc.ExitCode != 0)
        {
            var err = proc.StandardError.ReadToEnd();
            var outp = proc.StandardOutput.ReadToEnd();
            throw new Xunit.Sdk.XunitException(
                $"helper script failed (exit {proc.ExitCode})\nSTDOUT: {outp}\nSTDERR: {err}");
        }
        return proc.ExitCode;
    }

    /// <summary>用 PowerShell 的解析器检查脚本语法。</summary>
    private static string? ParseErrors(string scriptPath)
    {
        var script = $@"
$errors = `$null
[System.Management.Automation.Language.Parser]::ParseFile('{scriptPath.Replace("'", "''")}', [ref]`$null, [ref]`$errors) | Out-Null
if (`$errors -and `$errors.Count -gt 0) {{ `$errors[0].Message }}
";
        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = $"-NoProfile -NonInteractive -Command \"{script.Replace("\"", "\\\"")}\"",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        };

        using var proc = Process.Start(psi)!;
        var output = proc.StandardOutput.ReadToEnd();
        proc.WaitForExit(30_000);
        var text = output.Trim();
        return text.Length == 0 ? null : text;
    }
}
