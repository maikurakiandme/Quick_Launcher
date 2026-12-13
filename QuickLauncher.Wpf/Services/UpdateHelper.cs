using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using System.Threading;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// 覆盖文件的助手进程。
///
/// 运行中的 exe / dll 是被占用的，没法直接覆盖。所以：
/// 起一个后台 PowerShell，等本进程退出后再把新文件盖上去，然后重启应用。
///
/// 脚本内容只用 ASCII：Windows PowerShell 5.1 按 ANSI 读 .ps1，
/// 里面带中文会解析失败。
/// </summary>
public static class UpdateHelper
{
    /// <summary>结果文件名（助手进程写，应用下次启动时读）。</summary>
    public const string ResultFileName = "quicklauncher-update-result.txt";
    /// <summary>结果文件放在固定位置：应用下次启动时才知道去哪儿找。</summary>
    public static string ResultPath
        => Path.Combine(Path.GetTempPath(), "QuickLauncher", ResultFileName);

    /// <summary>
    /// 后台脚本内容（公开出来便于测试直接跑一遍）。
    ///
    /// 重要：脚本内容必须是纯 ASCII！Windows PowerShell 5.1 按 ANSI 读 .ps1，
    /// 里面出现非 ASCII 字符会直接把语法解析搞崩。
    /// </summary>
    public const string Script = """
param(
  [int]$WaitPid,
  [string]$SourceDir,
  [string]$TargetDir,
  [string]$Files,
  [string]$ExePath,
  [string]$ResultPath,
  [string]$StartedPath
)
$ErrorActionPreference = 'Continue'
$copied = @()
try {
  # 心跳标记：主程序靠它确认助手真的跑起来了。
  # 脚本被 PowerShell 执行策略拦掉时，这个文件不会出现，主程序就能报错而不是默默退出。
  if ($StartedPath) { 'started' | Out-File -FilePath $StartedPath -Encoding ASCII -ErrorAction SilentlyContinue }
  if ($WaitPid -gt 0) { Wait-Process -Id $WaitPid -ErrorAction SilentlyContinue }
  $names = @($Files -split ';' | Where-Object { $_ })
  foreach ($n in $names) {
    $src = Join-Path $SourceDir $n
    $dst = Join-Path $TargetDir $n
    if (-not (Test-Path -LiteralPath $src)) { throw "payload missing: $n" }
    if (Test-Path -LiteralPath $dst) {
      Copy-Item -LiteralPath $dst -Destination ($dst + '.qlbak') -Force -ErrorAction Stop
    }
    Copy-Item -LiteralPath $src -Destination $dst -Force -ErrorAction Stop
    $copied += $n
  }
  # remove backups after a successful run
  foreach ($n in $copied) {
    $bak = (Join-Path $TargetDir $n) + '.qlbak'
    if (Test-Path -LiteralPath $bak) { Remove-Item -LiteralPath $bak -Force -ErrorAction SilentlyContinue }
  }
  # remove the temporary payload after a successful run
  if ($SourceDir -and (Test-Path -LiteralPath $SourceDir)) {
    Remove-Item -LiteralPath $SourceDir -Recurse -Force -ErrorAction SilentlyContinue
  }
  'ok' | Out-File -FilePath $ResultPath -Encoding ASCII
  if ($ExePath -and (Test-Path -LiteralPath $ExePath)) {
    Start-Process -FilePath $ExePath | Out-Null
  }
} catch {
  # rollback: restore the backups
  foreach ($n in $copied) {
    $bak = (Join-Path $TargetDir $n) + '.qlbak'
    if (Test-Path -LiteralPath $bak) {
      Copy-Item -LiteralPath $bak -Destination (Join-Path $TargetDir $n) -Force -ErrorAction SilentlyContinue
      Remove-Item -LiteralPath $bak -Force -ErrorAction SilentlyContinue
    }
  }
  ('failed: ' + $_.Exception.Message) | Out-File -FilePath $ResultPath -Encoding ASCII
}
""";

    /// <summary>
    /// 整包安装的脚本：等本进程退出 → 备份用户配置 → 静默安装 → 把配置放回去。
    ///
    /// 为什么要在安装前后备份配置：旧版本安装包的卸载组件会把安装目录整个清空
    /// （RemoveFile Name="*"），升级时旧版先卸载，用户的 folders.json 会被一起删掉。
    /// </summary>
    public const string MsiScript = """
param(
  [int]$WaitPid,
  [string]$MsiPath,
  [string]$ConfigDir,
  [string]$BackupDir,
  [string]$ResultPath,
  [string]$StartedPath
)
$ErrorActionPreference = 'Continue'
$names = @('folders.json', 'folders.json.bak', 'settings.json')
try {
  # 心跳标记（同上）
  if ($StartedPath) { 'started' | Out-File -FilePath $StartedPath -Encoding ASCII -ErrorAction SilentlyContinue }
  if ($WaitPid -gt 0) { Wait-Process -Id $WaitPid -ErrorAction SilentlyContinue }

  if ($ConfigDir -and (Test-Path -LiteralPath $ConfigDir)) {
    New-Item -ItemType Directory -Force -Path $BackupDir | Out-Null
    foreach ($n in $names) {
      $src = Join-Path $ConfigDir $n
      if (Test-Path -LiteralPath $src) {
        Copy-Item -LiteralPath $src -Destination (Join-Path $BackupDir $n) -Force -ErrorAction SilentlyContinue
      }
    }
  }

  $proc = Start-Process -FilePath 'msiexec.exe' -ArgumentList '/i', ('"' + $MsiPath + '"'), '/qb', '/norestart' -Wait -PassThru

  if ($ConfigDir -and (Test-Path -LiteralPath $BackupDir)) {
    foreach ($n in $names) {
      $bak = Join-Path $BackupDir $n
      $dst = Join-Path $ConfigDir $n
      if ((Test-Path -LiteralPath $bak) -and -not (Test-Path -LiteralPath $dst)) {
        Copy-Item -LiteralPath $bak -Destination $dst -Force -ErrorAction SilentlyContinue
      }
    }
  }

  if ($proc.ExitCode -eq 0) {
    'ok' | Out-File -FilePath $ResultPath -Encoding ASCII
  } else {
    ('failed: msiexec exit code ' + $proc.ExitCode) | Out-File -FilePath $ResultPath -Encoding ASCII
  }
} catch {
  ('failed: ' + $_.Exception.Message) | Out-File -FilePath $ResultPath -Encoding ASCII
}
""";

    /// <summary>
    /// 助手脚本的公共命令行前缀。
    ///
    /// <b>-ExecutionPolicy Bypass 不能少</b>：Windows 的 PowerShell 执行策略默认是
    /// Restricted，会直接拦掉 .ps1 脚本（报“在此系统上禁止运行脚本”），
    /// 助手进程秒退 → 主程序退出但文件一个没换 → 用户看到“版本没变”。
    /// 命令行上的 Bypass 只影响这一个会话，不会改动系统设置。
    /// </summary>
    private const string PowerShellPrefix =
        "-NoProfile -NonInteractive -ExecutionPolicy Bypass -WindowStyle Hidden -File ";

    /// <summary>
    /// 起一个助手进程执行替换。返回结果文件路径（应用下次启动时读它）。
    /// </summary>
    public static string Schedule(AppUpdatePlan plan, out int helperPid)
        => Schedule(plan, Environment.ProcessId, ResultPath, out helperPid);

    /// <summary>
    /// 起一个助手进程执行替换。<paramref name="waitPid"/> 是助手要等待退出的进程
    /// （一般是主程序自己；测试里传 0 表示不等）。
    /// </summary>
    public static string Schedule(AppUpdatePlan plan, int waitPid, out int helperPid)
        => Schedule(plan, waitPid, ResultPath, out helperPid);

    /// <summary>
    /// 起一个助手进程执行替换。
    /// <paramref name="resultPath"/> 指定结果文件位置（生产用 <see cref="ResultPath"/>；
    /// 测试要用临时路径，否则会往真实的结果文件里写东西）。
    /// </summary>
    public static string Schedule(AppUpdatePlan plan, int waitPid, string resultPath, out int helperPid)
    {
        var workDir = Path.Combine(Path.GetTempPath(), "QuickLauncher", "apply-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);

        var scriptPath = Path.Combine(workDir, "apply-update.ps1");
        File.WriteAllText(scriptPath, Script, new UTF8Encoding(false));
        var startedPath = Path.Combine(workDir, "started.txt");

        var resolvedResultPath = Path.GetFullPath(resultPath);
        Directory.CreateDirectory(Path.GetDirectoryName(resolvedResultPath)!);

        // 上一次的结果先清掉，免得把旧结果当成本次的
        try { if (File.Exists(resolvedResultPath)) File.Delete(resolvedResultPath); } catch { /* best effort */ }

        var args = new StringBuilder()
            .Append(PowerShellPrefix).Append('"').Append(scriptPath).Append('"')
            .Append(" -WaitPid ").Append(waitPid)
            .Append(" -SourceDir \"").Append(plan.SourceDir).Append('"')
            .Append(" -TargetDir \"").Append(plan.TargetDir).Append('"')
            .Append(" -Files \"").Append(string.Join(';', plan.Files)).Append('"')
            .Append(" -ExePath \"").Append(plan.ExePath).Append('"')
            .Append(" -ResultPath \"").Append(resolvedResultPath).Append('"')
            .Append(" -StartedPath \"").Append(startedPath).Append('"')
            .ToString();

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = args,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        var proc = Process.Start(psi) ?? throw new InvalidOperationException("无法启动更新助手进程。");
        helperPid = proc.Id;
        WaitForHelperReady(proc, startedPath);
        return resolvedResultPath;
    }

    /// <summary>
    /// 确认助手进程真的跑起来了（最多等 5 秒）。
    ///
    /// 脚本被策略拦掉、PowerShell 起不来、%TEMP% 不可写……这些情况下助手会秒退。
    /// 这时必须抛错让主程序把原因告诉用户，而不是默默退出——
    /// 否则用户只会看到“程序关了，版本却没变”。
    ///
    /// 判据是脚本自己写的“心跳标记”文件：只有真正跑起来才会写。
    /// </summary>
    private static void WaitForHelperReady(Process proc, string startedPath)
    {
        // 10 秒：慢机器上 PowerShell 冷启动可能要几秒；真出问题时助手会秒退，
        // 循环里 HasExited 会立刻发现，不会真的等满。
        var deadline = DateTime.UtcNow.AddSeconds(10);
        while (DateTime.UtcNow < deadline)
        {
            if (File.Exists(startedPath)) return;
            if (proc.HasExited)
            {
                throw new InvalidOperationException(
                    $"更新助手启动失败（退出码 {proc.ExitCode}）。" +
                    "常见原因：PowerShell 执行策略禁止运行脚本，或临时目录不可写。");
            }
            Thread.Sleep(100);
        }
        throw new InvalidOperationException("更新助手启动超时（10 秒没有响应），更新已取消。");
    }

    /// <summary>
    /// 清理临时目录里的陈旧残留（.part 下载碎片、patch-* 工作目录）。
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

            foreach (var dir in Directory.EnumerateDirectories(root, "patch-*"))
            {
                try
                {
                    if (Directory.GetLastWriteTime(dir) < cutoff) Directory.Delete(dir, recursive: true);
                }
                catch { /* best effort */ }
            }

            // 助手工作目录（脚本 + 心跳标记）用完就没人要了
            foreach (var pattern in new[] { "apply-*", "install-*" })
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

    /// <summary>
    /// 整包安装（运行时变了 / 增量不可用时用）：等本进程退出后静默跑 msiexec，
    /// 安装前后保护用户的配置文件。
    /// </summary>
    public static string ScheduleMsiInstall(string msiPath, string configDir, out int helperPid)
    {
        var workDir = Path.Combine(Path.GetTempPath(), "QuickLauncher", "install-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);

        var scriptPath = Path.Combine(workDir, "install-update.ps1");
        File.WriteAllText(scriptPath, MsiScript, new UTF8Encoding(false));
        var startedPath = Path.Combine(workDir, "started.txt");

        var resultPath = ResultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(resultPath)!);
        try { if (File.Exists(resultPath)) File.Delete(resultPath); } catch { /* best effort */ }

        var backupDir = Path.Combine(workDir, "config-backup");

        var args = new StringBuilder()
            .Append(PowerShellPrefix).Append('"').Append(scriptPath).Append('"')
            .Append(" -WaitPid ").Append(Environment.ProcessId)
            .Append(" -MsiPath \"").Append(msiPath).Append('"')
            .Append(" -ConfigDir \"").Append(configDir).Append('"')
            .Append(" -BackupDir \"").Append(backupDir).Append('"')
            .Append(" -ResultPath \"").Append(resultPath).Append('"')
            .Append(" -StartedPath \"").Append(startedPath).Append('"')
            .ToString();

        var psi = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            Arguments = args,
            UseShellExecute = false,
            CreateNoWindow = true,
        };

        var proc = Process.Start(psi) ?? throw new InvalidOperationException("无法启动安装助手进程。");
        helperPid = proc.Id;
        WaitForHelperReady(proc, startedPath);
        return resultPath;
    }
}
