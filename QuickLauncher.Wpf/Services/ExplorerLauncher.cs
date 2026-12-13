using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace QuickLauncher.Wpf.Services;

public sealed class ExplorerLauncher
{
    public event Action<string>? Log;

    // Wait timing (ms) - matches v1.0 launcher.ps1
    private const int FirstExplorerWaitMs = 4000;
    private const int FindWindowRetryMs   = 1000;
    private const int FindWindowMaxRetry  = 30;
    private const int ForegroundWaitMs    = 800;
    private const int RefocusWaitMs       = 200;
    private const int AfterCtrlTMs        = 800;
    private const int AfterCtrlLMs        = 400;
    private const int AfterPasteMs        = 100;
    private const int AfterEnterMs        = 1500;
    private const int TabCreateRetries   = 3;

    /// <summary>Explorer.exe by absolute path - never resolved through PATH.</summary>
    private static string ExplorerPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    /// <summary>
    /// 打开一个资源管理器窗口，并把其余目录加成 Tab。
    ///
    /// 返回值说明这次启动到底成没成（调用方要靠它决定要不要自动退出），
    /// 日志里的信息不变。
    /// </summary>
    public async Task<LaunchResult> LaunchAsync(IReadOnlyList<string> folders, CancellationToken cancellationToken = default)
    {
        if (folders.Count == 0)
        {
            Log?.Invoke("[WARN] No folders configured");
            return new LaunchResult { Requested = 0, Failure = LaunchFailure.NoFolders };
        }

        Log?.Invoke("Folders to open as Tabs:");
        var valid = new List<string>();
        var skipped = 0;
        foreach (var f in folders)
        {
            if (PathRules.IsNetworkPath(f))
            {
                Log?.Invoke($"  [SKIP] {f}  (network path - skipped on purpose)");
                skipped++;
                continue;
            }
            if (!PathRules.IsUsablePath(f))
            {
                Log?.Invoke($"  [SKIP] {f}  (not an absolute path)");
                skipped++;
                continue;
            }
            if (Directory.Exists(f))
            {
                Log?.Invoke($"  [OK]   {f}");
                valid.Add(f);
            }
            else
            {
                Log?.Invoke($"  [MISS] {f}");
                skipped++;
            }
        }
        if (valid.Count == 0)
        {
            Log?.Invoke("[ERROR] No valid folders to open");
            return new LaunchResult { Requested = folders.Count, Skipped = skipped, Failure = LaunchFailure.NoValidFolders };
        }

        var tabCount = valid.Count - 1;
        Log?.Invoke($"Will open 1 window + {tabCount} new tab(s)");

        // Remember the Explorer windows that already exist. Without this we
        // would grab the FIRST CabinetWClass window on the desktop, which is
        // often an unrelated window the user already had open.
        var knownWindows = Win32.FindCabinetWindows()
            .Select(c => c.Hwnd.ToInt64())
            .ToHashSet();

        // 1. Start first explorer
        var first = valid[0];
        Log?.Invoke($"[1] Starting first explorer: {first}");
        Process.Start(new ProcessStartInfo
        {
            FileName = ExplorerPath,
            Arguments = $"\"{first}\"",
            UseShellExecute = true,
        });

        // 2. Allow foreground
        Win32.AllowSetForegroundWindow((uint)Process.GetCurrentProcess().Id);
        Log?.Invoke($"[2] Waiting {FirstExplorerWaitMs}ms for explorer to load...");
        await Task.Delay(FirstExplorerWaitMs, cancellationToken);

        // 3. Find the CabinetWClass window that belongs to THIS launch
        Log?.Invoke("[3] Finding explorer window (CabinetWClass enumeration)...");
        var target = await FindTargetWindowAsync(knownWindows, first, cancellationToken);
        if (target is null)
        {
            Log?.Invoke("[ERROR] Could not find CabinetWClass window. Explorer failed to start?");
            return new LaunchResult { Requested = folders.Count, Opened = 0, Skipped = skipped, Failure = LaunchFailure.WindowNotFound };
        }

        var hwnd = target.Hwnd;
        var pid = target.Pid;
        var title = target.Title;
        Log?.Invoke($"    Window handle: {hwnd}  PID: {pid}  Title: {title}");

        // 4. Bring to foreground
        Log?.Invoke("[4] Bringing window to foreground");
        Win32.ShowWindow(hwnd, Win32.SW_RESTORE);
        Win32.BringWindowToTop(hwnd);
        Win32.SetForegroundWindow(hwnd);
        await Task.Delay(ForegroundWaitMs, cancellationToken);

        if (Win32.GetForegroundWindow() == hwnd)
            Log?.Invoke("    OK - explorer is in foreground");
        else
            Log?.Invoke("    [WARN] Explorer NOT in foreground. SendKeys may not work. Please click explorer window once.");

        // 4b. Wait until the tab bar exists. A Ctrl+T sent before that is
        // swallowed by Explorer and the folder ends up in the current tab.
        await WaitForTabBarAsync(hwnd, cancellationToken);

        // 5. Add remaining folders as tabs
        for (int i = 1; i < valid.Count; i++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var folder = valid[i];
            Log?.Invoke($"[5.{i}] Adding new Tab: {folder}");

            Win32.SetForegroundWindow(hwnd);
            await Task.Delay(RefocusWaitMs, cancellationToken);

            Log?.Invoke("      Sending Ctrl+T...");
            var tabsBefore = ExplorerTabBar.CountTabs(hwnd);
            SendKeysService.CtrlT();
            await Task.Delay(AfterCtrlTMs, cancellationToken);

            if (!await ConfirmTabAddedAsync(hwnd, tabsBefore, cancellationToken))
            {
                Log?.Invoke("      [WARN] The new tab did not appear - retrying...");
                for (int attempt = 0; attempt < TabCreateRetries; attempt++)
                {
                    Win32.SetForegroundWindow(hwnd);
                    await Task.Delay(RefocusWaitMs, cancellationToken);
                    tabsBefore = ExplorerTabBar.CountTabs(hwnd);
                    SendKeysService.CtrlT();
                    await Task.Delay(AfterCtrlTMs, cancellationToken);
                    if (await ConfirmTabAddedAsync(hwnd, tabsBefore, cancellationToken)) break;
                }
            }

            Log?.Invoke("      Sending Ctrl+L (focus address bar)...");
            SendKeysService.CtrlL();
            await Task.Delay(AfterCtrlLMs, cancellationToken);

            // Capture the WHOLE clipboard, not just its text: the user may
            // have copied files or an image that must survive this launch.
            var saved = ClipboardService.Capture();
            try
            {
                if (ClipboardService.TrySetText(folder))
                {
                    await Task.Delay(AfterPasteMs, cancellationToken);
                    Log?.Invoke("      Pasting path (Ctrl+V)...");
                    SendKeysService.CtrlV();
                    await Task.Delay(AfterEnterMs - AfterPasteMs, cancellationToken);
                }
                else
                {
                    // The clipboard is locked by another application. Typing the
                    // path is slower and the IME may mangle it, but it is much
                    // better than aborting the whole launch.
                    Log?.Invoke("      [WARN] Clipboard is busy - typing the path instead.");
                    SendKeysService.Send(SendKeysService.Escape(folder));
                    await Task.Delay(AfterEnterMs - AfterPasteMs, cancellationToken);
                }
            }
            finally
            {
                ClipboardService.Restore(saved);
            }

            Log?.Invoke("      Sending Enter...");
            SendKeysService.Enter();
            await Task.Delay(AfterEnterMs, cancellationToken);
        }

        // Final foreground
        Win32.SetForegroundWindow(hwnd);
        Win32.BringWindowToTop(hwnd);

        Log?.Invoke("===== Done =====");
        Log?.Invoke($"Requested: 1 window + {tabCount} new tab(s)");

        return new LaunchResult
        {
            Requested = folders.Count,
            Opened = valid.Count,
            Skipped = skipped,
            Failure = LaunchFailure.None,
        };
    }

    /// <summary>
    /// Find the Explorer window created by this launch.
    /// Preference order: a window that did not exist before -&gt; a window whose
    /// title matches the folder we opened -&gt; the first window (last resort).
    /// </summary>
    private async Task<Win32.CabinetWindow?> FindTargetWindowAsync(
        HashSet<long> knownWindows, string firstFolder, CancellationToken cancellationToken)
    {
        var leaf = SafeLeafName(firstFolder);

        for (int retry = 0; retry < FindWindowMaxRetry; retry++)
        {
            var cabinets = Win32.FindCabinetWindows();
            if (cabinets.Count > 0)
            {
                var fresh = cabinets.FirstOrDefault(c => !knownWindows.Contains(c.Hwnd.ToInt64()));
                if (fresh != null)
                {
                    Log?.Invoke($"    Found new explorer window (was not open before).");
                    return fresh;
                }

                if (!string.IsNullOrEmpty(leaf))
                {
                    var byTitle = cabinets.FirstOrDefault(c =>
                        c.Title.Contains(leaf, StringComparison.OrdinalIgnoreCase));
                    if (byTitle != null)
                    {
                        Log?.Invoke($"    Reusing existing explorer window showing '{leaf}'.");
                        return byTitle;
                    }
                }

                // Fall back to the first window, but keep looking a few times:
                // the new window may not have been created yet.
                if (retry >= 3)
                {
                    Log?.Invoke("    [WARN] No new window appeared - falling back to the first explorer window.");
                    return cabinets[0];
                }
            }

            Log?.Invoke($"    Retry {retry} - no CabinetWClass yet, waiting {FindWindowRetryMs}ms...");
            await Task.Delay(FindWindowRetryMs, cancellationToken);
        }

        return null;
    }

    private static string SafeLeafName(string path)
    {
        try
        {
            var trimmed = path.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var leaf = Path.GetFileName(trimmed);
            return string.IsNullOrEmpty(leaf) ? "" : leaf;
        }
        catch
        {
            return "";
        }
    }

    /// <summary>
    /// Wait until the Explorer window shows its tab bar. Returns the tab count,
    /// or ExplorerTabBar.NoTabBar / Unknown when it cannot be determined.
    /// </summary>
    private async Task<int> WaitForTabBarAsync(IntPtr hwnd, CancellationToken cancellationToken)
    {
        const int maxWaitMs = 15000;
        const int pollMs = 500;

        int waited = 0;
        while (waited < maxWaitMs)
        {
            var count = ExplorerTabBar.CountTabs(hwnd);
            if (count == ExplorerTabBar.NoTabBar)
            {
                Log?.Invoke("    [INFO] This Explorer window has no tab bar (Windows 10?) - folders will open in separate windows.");
                return count;
            }
            if (count > 0)
            {
                Log?.Invoke($"    Tab bar ready ({count} tab(s)).");
                return count;
            }

            if (waited == 0)
                Log?.Invoke("    Waiting for the Explorer tab bar to appear...");
            await Task.Delay(pollMs, cancellationToken);
            waited += pollMs;
        }

        Log?.Invoke("    [WARN] Tab bar did not appear in time - continuing anyway.");
        return ExplorerTabBar.Unknown;
    }

    /// <summary>Check whether the tab count grew after sending Ctrl+T.</summary>
    private async Task<bool> ConfirmTabAddedAsync(IntPtr hwnd, int tabsBefore, CancellationToken cancellationToken)
    {
        if (tabsBefore == ExplorerTabBar.NoTabBar || tabsBefore == ExplorerTabBar.Unknown)
            return true; // cannot verify - do not fight the user over it

        await Task.Delay(300, cancellationToken);
        var tabsAfter = ExplorerTabBar.CountTabs(hwnd);
        if (tabsAfter == ExplorerTabBar.NoTabBar || tabsAfter == ExplorerTabBar.Unknown)
            return true;

        return tabsAfter > tabsBefore;
    }
}
