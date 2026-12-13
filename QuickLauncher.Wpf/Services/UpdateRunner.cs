using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// 「助手模式」：程序自己给自己打补丁。
///
/// <para><b>为什么不用 PowerShell 脚本</b>（曾经的方案，踩了三次坑）：</para>
/// <list type="bullet">
/// <item>脚本能不能跑取决于机器的<b>执行策略</b>（默认 Restricted，直接拦掉 .ps1）</item>
/// <item>PowerShell 5.1 按 <b>ANSI</b> 读 .ps1，脚本里一个中文字符就可能把语法搞崩</item>
/// <item>路径参数要过一遍 <b>Windows 的命令行转义规则</b>，目录名末尾的 "\" 会把后面的
///       -Files / -ExePath 一起吞掉，助手"成功"地一个文件都不换</item>
/// </list>
/// <para>这三个坑的共同点：<b>依赖运行环境，且失败是静默的</b>。</para>
///
/// <para>现在的做法：程序以 <c>--apply-patch</c> 参数再启动一个自己，
/// 由那个实例来覆盖文件——全是 .NET 代码，没有脚本、没有策略、没有转义。
/// 覆盖时用「改名让位」的办法解决「运行中的 exe/dll 被占用」：
/// Windows 允许给已加载的镜像改名（加载器用 FILE_SHARE_DELETE 打开的），
/// 所以旧文件改名让位 → 新文件就位 → 再删掉旧文件。</para>
/// </summary>
public static class UpdateRunner
{
    /// <summary>覆盖用的中间后缀。</summary>
    private const string NewSuffix = ".qlnew";

    /// <summary>旧文件让位时的后缀。</summary>
    private const string OldSuffix = ".qlold";

    /// <summary>
    /// 命令行里带这些参数就说明「我是来打补丁的」，不是来开界面的。
    /// </summary>
    public static bool IsHelperMode(string[] args)
        => args.Any(a => a.Equals("--apply-patch", StringComparison.OrdinalIgnoreCase)
                      || a.Equals("--install-msi", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 执行助手模式的工作。返回进程退出码。
    /// </summary>
    public static int Run(string[] args)
    {
        var options = ParseOptions(args);

        try
        {
            // 先报个到：主程序看到心跳标记才知道助手真的起来了。
            WriteStartedMarker(options.GetValueOrDefault("--started"));

            // 等主程序退出——它退出后文件才不再被占用。
            var waitPid = ParseInt(options.GetValueOrDefault("--wait-pid"));
            if (waitPid > 0) WaitForProcessExit(waitPid);

            if (options.ContainsKey("--apply-patch"))
            {
                var payload = options.GetValueOrDefault("--payload") ?? "";
                var target = options.GetValueOrDefault("--target") ?? "";
                var files = SplitFiles(options.GetValueOrDefault("--files"));
                var result = options.GetValueOrDefault("--result") ?? "";

                ApplyPatch(payload, target, files, result);
                Restart(options.GetValueOrDefault("--restart"));
                return 0;
            }

            if (options.ContainsKey("--install-msi"))
            {
                var msi = options.GetValueOrDefault("--msi") ?? "";
                var configDir = options.GetValueOrDefault("--config-dir") ?? "";
                var result = options.GetValueOrDefault("--result") ?? "";

                InstallMsi(msi, configDir, result);
                return 0;
            }

            return 2;
        }
        catch (Exception ex)
        {
            // 失败也要留下痕迹：主程序下次启动会把它显示给用户。
            var result = options.GetValueOrDefault("--result");
            if (!string.IsNullOrEmpty(result)) WriteResult(result, "failed: " + ex.Message);
            return 1;
        }
    }

    /// <summary>
    /// 把 payload 里的文件覆盖到 target。
    ///
    /// 覆盖策略：先复制成 .qlnew → 旧文件改名成 .qlold（运行中的也能改名）→
    /// 新文件改名到位 → 全部成功后再删 .qlold。中途失败就把 .qlold 改回去。
    /// </summary>
    public static void ApplyPatch(string payloadDir, string targetDir, IReadOnlyList<string> files, string resultPath)
    {
        var replaced = new List<string>();
        try
        {
            foreach (var name in files)
            {
                var src = Path.Combine(payloadDir, name);
                var dst = Path.Combine(targetDir, name);

                if (!File.Exists(src))
                    throw new FileNotFoundException($"payload missing: {name}", src);

                var staged = dst + NewSuffix;
                File.Copy(src, staged, overwrite: true);

                var old = dst + OldSuffix;
                var hadOld = File.Exists(dst);
                if (hadOld)
                {
                    if (File.Exists(old)) File.Delete(old);
                    File.Move(dst, old);   // 运行中的 exe/dll 也能改名（Windows 允许）
                }

                try
                {
                    File.Move(staged, dst, overwrite: true);
                }
                catch
                {
                    // 新文件没能就位 → 把旧的放回去
                    if (hadOld && File.Exists(old)) File.Move(old, dst, overwrite: true);
                    throw;
                }

                replaced.Add(name);
            }

            // 全部成功：清掉旧文件和临时文件
            foreach (var name in replaced)
            {
                TryDelete(Path.Combine(targetDir, name) + OldSuffix);
            }

            // 旧文件（.qlold）现在可能还被本进程占用（加载器不给 DELETE 权限），
            // 删不掉 —— 把清单写下来，下次启动时由应用删（那时进程已经退出）。
            WriteCleanupList(resultPath, replaced.Select(n => Path.Combine(targetDir, n) + OldSuffix));

            WriteResult(resultPath, "ok");
        }
        catch (Exception ex)
        {
            // 回滚：把 .qlold 改回去
            foreach (var name in replaced)
            {
                var old = Path.Combine(targetDir, name) + OldSuffix;
                var dst = Path.Combine(targetDir, name);
                try
                {
                    if (File.Exists(old))
                    {
                        File.Copy(old, dst, overwrite: true);
                        File.Delete(old);
                    }
                }
                catch
                {
                    // 回滚失败也只能这样了，至少结果文件里有原因
                }
            }

            WriteResult(resultPath, "failed: " + ex.Message);
            throw;
        }
    }

    /// <summary>
    /// 整包安装：备份用户配置 → 静默跑 msiexec → 把配置放回去。
    ///
    /// 为什么要备份配置：旧版安装包的卸载组件会把安装目录整个清空
    /// （RemoveFile Name="*"），升级时旧版先卸载，用户的 folders.json 会被一起删掉。
    /// </summary>
    public static void InstallMsi(string msiPath, string configDir, string resultPath)
    {
        var names = new[] { "folders.json", "folders.json.bak", "settings.json", "settings.json.bak" };
        var backupDir = Path.Combine(Path.GetTempPath(), "QuickLauncher", "config-backup-" + Guid.NewGuid().ToString("N"));
        var backedUp = new List<string>();

        try
        {
            if (!string.IsNullOrEmpty(configDir) && Directory.Exists(configDir))
            {
                Directory.CreateDirectory(backupDir);
                foreach (var name in names)
                {
                    var src = Path.Combine(configDir, name);
                    if (!File.Exists(src)) continue;
                    File.Copy(src, Path.Combine(backupDir, name), overwrite: true);
                    backedUp.Add(name);
                }
            }

            var psi = new ProcessStartInfo
            {
                FileName = "msiexec.exe",
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            psi.ArgumentList.Add("/i");
            psi.ArgumentList.Add(msiPath);
            psi.ArgumentList.Add("/qb");
            psi.ArgumentList.Add("/norestart");

            using var proc = Process.Start(psi) ?? throw new InvalidOperationException("无法启动 msiexec。");
            proc.WaitForExit();

            if (proc.ExitCode != 0)
                throw new InvalidOperationException("msiexec exit code " + proc.ExitCode);

            // 安装把配置删掉了就放回去
            if (backedUp.Count > 0 && Directory.Exists(backupDir))
            {
                foreach (var name in backedUp)
                {
                    var dst = Path.Combine(configDir, name);
                    if (File.Exists(dst)) continue;
                    var bak = Path.Combine(backupDir, name);
                    if (File.Exists(bak)) File.Copy(bak, dst, overwrite: true);
                }
            }

            WriteResult(resultPath, "ok");
        }
        catch (Exception ex)
        {
            WriteResult(resultPath, "failed: " + ex.Message);
            throw;
        }
        finally
        {
            TryDelete(backupDir);
        }
    }

    /// <summary>写心跳标记：主程序靠它确认助手真的起来了。</summary>
    private static void WriteStartedMarker(string? path)    {
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, "started");
        }
        catch
        {
            // 心跳写不出来不影响主流程
        }
    }

    /// <summary>写结果文件（主程序下次启动时读）。</summary>
    private static void WriteResult(string path, string text)    {
        if (string.IsNullOrEmpty(path)) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, text);
        }
        catch
        {
            // 写不出来就算了
        }
    }

    /// <summary>
    /// 写下「下次启动要删的临时文件」清单。
    ///
    /// 旧文件（.qlold）在助手进程里可能删不掉——加载器不给 DELETE 权限，
    /// 只能等助手退出后由应用删。
    /// </summary>
    private static void WriteCleanupList(string resultPath, IEnumerable<string> paths)
    {
        if (string.IsNullOrEmpty(resultPath)) return;
        try
        {
            File.WriteAllLines(resultPath + ".cleanup", paths);
        }
        catch
        {
            // best effort
        }
    }

    /// <summary>
    /// 读并删除「上次更新留下的临时文件」清单。
    /// 助手进程退出后那些文件已经不被占用，这时删得掉。
    /// </summary>
    public static int CleanupLeftovers(string resultPath)
    {
        var count = 0;
        try
        {
            var path = resultPath + ".cleanup";
            if (!File.Exists(path)) return 0;
            foreach (var line in File.ReadAllLines(path))
            {
                if (string.IsNullOrWhiteSpace(line)) continue;
                try
                {
                    if (File.Exists(line)) { File.Delete(line); count++; }
                }
                catch { /* best effort */ }
            }
            File.Delete(path);
        }
        catch
        {
            // 清理失败不影响启动
        }
        return count;
    }

    /// <summary>等某个进程退出（主程序退出后文件才不再被占用）。</summary>
    private static void WaitForProcessExit(int pid)
    {
        try
        {
            using var proc = Process.GetProcessById(pid);
            proc.WaitForExit(120_000);
        }
        catch (ArgumentException)
        {
            // 进程已经没了（正常情况）
        }
    }

    /// <summary>打完补丁把应用重新拉起来。</summary>
    private static void Restart(string? exePath)
    {
        if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath)) return;
        try
        {
            Process.Start(new ProcessStartInfo { FileName = exePath, UseShellExecute = false });
        }
        catch
        {
            // 拉不起来就算了，用户自己双击也行
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch
        {
            // best effort
        }
    }

    private static IReadOnlyList<string> SplitFiles(string? files)
        => string.IsNullOrEmpty(files)
            ? Array.Empty<string>()
            : files.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

    private static int ParseInt(string? value)
        => int.TryParse(value, out var n) ? n : 0;

    /// <summary>解析 --key value 形式的命令行。</summary>
    private static Dictionary<string, string> ParseOptions(string[] args)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < args.Length; i++)
        {
            var key = args[i];
            if (!key.StartsWith("--", StringComparison.Ordinal)) continue;
            var value = i + 1 < args.Length && !args[i + 1].StartsWith("--", StringComparison.Ordinal)
                ? args[++i]
                : "";
            result[key] = value;
        }
        return result;
    }
}
