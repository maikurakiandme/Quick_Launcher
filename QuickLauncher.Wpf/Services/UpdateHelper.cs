using System;
using System.Diagnostics;
using System.IO;
using System.Text;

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
  [string]$ResultPath
)
$ErrorActionPreference = 'Continue'
$copied = @()
try {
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
  [string]$ResultPath
)
$ErrorActionPreference = 'Continue'
$names = @('folders.json', 'folders.json.bak', 'settings.json')
try {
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
    /// 起一个助手进程执行替换。返回结果文件路径（应用下次启动时读它）。
    /// </summary>
    public static string Schedule(AppUpdatePlan plan, out int helperPid)
    {
        var workDir = Path.Combine(Path.GetTempPath(), "QuickLauncher", "apply-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);

        var scriptPath = Path.Combine(workDir, "apply-update.ps1");
        File.WriteAllText(scriptPath, Script, new UTF8Encoding(false));

        var resultPath = ResultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(resultPath)!);

        // 上一次的结果先清掉，免得把旧结果当成本次的
        try { if (File.Exists(resultPath)) File.Delete(resultPath); } catch { /* best effort */ }

        var args = new StringBuilder()
            .Append("-NoProfile -NonInteractive -WindowStyle Hidden -File \"").Append(scriptPath).Append('"')
            .Append(" -WaitPid ").Append(Environment.ProcessId)
            .Append(" -SourceDir \"").Append(plan.SourceDir).Append('"')
            .Append(" -TargetDir \"").Append(plan.TargetDir).Append('"')
            .Append(" -Files \"").Append(string.Join(';', plan.Files)).Append('"')
            .Append(" -ExePath \"").Append(plan.ExePath).Append('"')
            .Append(" -ResultPath \"").Append(resultPath).Append('"')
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
        return resultPath;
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

        var resultPath = ResultPath;
        Directory.CreateDirectory(Path.GetDirectoryName(resultPath)!);
        try { if (File.Exists(resultPath)) File.Delete(resultPath); } catch { /* best effort */ }

        var backupDir = Path.Combine(workDir, "config-backup");

        var args = new StringBuilder()
            .Append("-NoProfile -NonInteractive -WindowStyle Hidden -File \"").Append(scriptPath).Append('"')
            .Append(" -WaitPid ").Append(Environment.ProcessId)
            .Append(" -MsiPath \"").Append(msiPath).Append('"')
            .Append(" -ConfigDir \"").Append(configDir).Append('"')
            .Append(" -BackupDir \"").Append(backupDir).Append('"')
            .Append(" -ResultPath \"").Append(resultPath).Append('"')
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
        return resultPath;
    }
}
