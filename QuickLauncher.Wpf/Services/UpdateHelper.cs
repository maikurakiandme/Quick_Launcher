using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// 更新助手（主程序这一侧）。
///
/// <para>干什么：运行中的 exe / dll 是被占用的，没法直接覆盖。所以起一个
/// <b>助手进程</b>（就是本程序自己，加 <c>--apply-patch</c> 参数再启动一次），
/// 等本进程退出后由它把新文件盖上去，然后重启应用。</para>
///
/// <para>为什么是「程序自己」而不是 PowerShell 脚本：脚本能不能跑取决于机器的
/// 执行策略，脚本里的中文会被 ANSI 解码搞坏，脚本的参数还要过一遍 Windows 的
/// 转义规则——这��个坑都失败得很安静（用户只看到「程序关了、版本没变」）。
/// 换成自己的代码就没有这些依赖。</para>
/// </summary>
public static class UpdateHelper
{
    /// <summary>结果文件名（助手进程写，应用下次启动时读）。</summary>
    public const string ResultFileName = "quicklauncher-update-result.txt";

    /// <summary>结果文件放在固定位置：应用下次启动时才知道去哪儿找。</summary>
    public static string ResultPath
        => Path.Combine(Path.GetTempPath(), "QuickLauncher", ResultFileName);

    /// <summary>上一次的结果（保留一份，排查问题时用）。</summary>
    public static string LastResultPath
        => Path.Combine(Path.GetTempPath(), "QuickLauncher", "quicklauncher-update-result.last.txt");

    /// <summary>
    /// 起一个助手进程执行替换。返回结果文件路径（应用下次启动时读它）。
    /// </summary>
    public static string Schedule(AppUpdatePlan plan, out int helperPid)
        => Schedule(plan, Environment.ProcessId, ResultPath, out helperPid);

    /// <summary>
    /// 起一个助手进程执行替换。
    /// <paramref name="waitPid"/> 是助手要等待退出的进程（一般是主程序自己；
    /// 测试里可以传 0 表示不等）。
    /// <paramref name="resultPath"/> 结果文件位置（测试要用临时路径，
    /// 不然会往生产的结果文件里写东西）。
    /// </summary>
    public static string Schedule(AppUpdatePlan plan, int waitPid, string resultPath, out int helperPid)
    {
        var workDir = Path.Combine(Path.GetTempPath(), "QuickLauncher", "apply-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);

        var resolvedResultPath = Path.GetFullPath(resultPath);
        Directory.CreateDirectory(Path.GetDirectoryName(resolvedResultPath)!);

        // 上一次的结果先清掉，免得把旧结果当成本次的
        try { if (File.Exists(resolvedResultPath)) File.Delete(resolvedResultPath); } catch { /* best effort */ }

        var startedPath = Path.Combine(workDir, "started.txt");

        var psi = new ProcessStartInfo
        {
            FileName = HelperExePath(),
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = AppContext.BaseDirectory,
        };

        // 必须用 ArgumentList：路径末尾的反斜杠会让手拼的命令行被
        // Windows 的转义规则搞坏（参数被吞 → 助手「成功」地一个文件都不换）。
        psi.ArgumentList.Add("--apply-patch");
        psi.ArgumentList.Add("--payload");
        psi.ArgumentList.Add(plan.SourceDir);
        psi.ArgumentList.Add("--target");
        psi.ArgumentList.Add(plan.TargetDir);
        psi.ArgumentList.Add("--files");
        psi.ArgumentList.Add(string.Join(';', plan.Files));
        psi.ArgumentList.Add("--result");
        psi.ArgumentList.Add(resolvedResultPath);
        psi.ArgumentList.Add("--started");
        psi.ArgumentList.Add(startedPath);
        psi.ArgumentList.Add("--wait-pid");
        psi.ArgumentList.Add(waitPid.ToString());
        psi.ArgumentList.Add("--restart");
        psi.ArgumentList.Add(plan.ExePath);

        var proc = Process.Start(psi) ?? throw new InvalidOperationException("无法启动更新助手进程。");
        helperPid = proc.Id;
        WaitForHelperReady(proc, startedPath);
        return resolvedResultPath;
    }

    /// <summary>
    /// 整包安装（运行时变了 / 增量不可用时用）：等本进程退出后静默跑 msiexec，
    /// 安装前后保护用户的配置文件。
    /// </summary>
    public static string ScheduleMsiInstall(string msiPath, string configDir, out int helperPid)
    {
        var workDir = Path.Combine(Path.GetTempPath(), "QuickLauncher", "install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);

        var startedPath = Path.Combine(workDir, "started.txt");

        var resultPath = ResultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(resultPath)!);
        try { if (File.Exists(resultPath)) File.Delete(resultPath); } catch { /* best effort */ }

        var psi = new ProcessStartInfo
        {
            FileName = HelperExePath(),
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = AppContext.BaseDirectory,
        };

        psi.ArgumentList.Add("--install-msi");
        psi.ArgumentList.Add("--msi");
        psi.ArgumentList.Add(msiPath);
        psi.ArgumentList.Add("--config-dir");
        psi.ArgumentList.Add(configDir);
        psi.ArgumentList.Add("--result");
        psi.ArgumentList.Add(resultPath);
        psi.ArgumentList.Add("--started");
        psi.ArgumentList.Add(startedPath);
        psi.ArgumentList.Add("--wait-pid");
        psi.ArgumentList.Add(Environment.ProcessId.ToString());

        var proc = Process.Start(psi) ?? throw new InvalidOperationException("无法启动安装助手进程。");
        helperPid = proc.Id;
        WaitForHelperReady(proc, startedPath);
        return resultPath;
    }

    /// <summary>
    /// 助手要用哪个可执行文件？
    ///
    /// 正常就是本程序自己（Environment.ProcessPath）。但在测试宿主里跑的时候，
    /// 那是测试进程，得换成 app 自己的 exe（测试输出目录里有）。
    /// </summary>
    private static string HelperExePath()
    {
        var own = Path.Combine(AppContext.BaseDirectory, AppManifest.AppBaseName + ".exe");
        if (File.Exists(own)) return own;
        return Environment.ProcessPath
            ?? throw new InvalidOperationException("找不到可执行文件路径，无法启动更新助手。");
    }

    /// <summary>
    /// 确认助手进程真的跑起来了（最多等 10 秒）。
    ///
    /// 助手起来后会先写一个心跳标记；写不出来就说明它压根没跑起来
    /// （文件被占用、权限不够等）。这时必须抛错让主程序把原因告诉用户，
    /// 而不是默默退出——否则用户只会看到「程序关了、版本没变」。
    /// </summary>
    private static void WaitForHelperReady(Process proc, string startedPath)
    {
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(startedPath)) return;
            if (proc.HasExited)
            {
                throw new InvalidOperationException(
                    $"更新助手启动失败（退出码 {proc.ExitCode}）。" +
                    "常见原因：安装目录不可写，或安全软件拦截了自启动的子进程。");
            }
            Thread.Sleep(100);
        }
        throw new InvalidOperationException("更新助手启动超时（10 秒没有响应），更新已取消。");
    }

    /// <summary>
    /// 清理临时目录里的陈旧残留（.part 下载碎片、patch-* / apply-* 工作目录）。
    ///
    /// 旧版本下载失败时会把整个安装包留在 .part 里（几十 MB），
    /// 不清掉的话临时目录会越积越多。只动 24 小时前的，且不碰正在用的。
    /// </summary>
    public static void CleanupStaleTempFiles()
    {
        try
        {
            var root = Path.Combine(Path.GetTempPath(), "QuickLauncher");
            if (!Directory.Exists(root)) return;

            var cutoff = DateTime.Now.AddHours(-24);

            foreach (var file in Directory.EnumerateFiles(root, "*.part"))
            {
                try
                {
                    if (File.GetLastWriteTime(file) < cutoff) File.Delete(file);
                }
                catch { /* best effort */ }
            }

            foreach (var pattern in new[] { "patch-*", "apply-*", "install-*" })
            {
                foreach (var dir in Directory.EnumerateDirectories(root, pattern))
                {
                    try
                    {
                        if (Directory.GetLastWriteTime(dir) < cutoff) Directory.Delete(dir, recursive: true);
                    }
                    catch { /* best effort */ }
                }
            }
        }
        catch
        {
            // 清理失败不影响启动。
        }
    }

    /// <summary>
    /// 读上一次更新的结果（助手进程写的）。
    /// "ok" = 成功；"failed: xxx" = 失败；null = 没有结果文件（没更新过）。
    /// </summary>
    public static string? ReadResult(string resultPath)
    {
        try
        {
            if (!File.Exists(resultPath)) return null;
            var text = File.ReadAllText(resultPath).Trim();
            return text.Length == 0 ? null : text;
        }
        catch
        {
            return null;
        }
    }
}
