using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// 在资源管理器里开标签页。
///
/// <para><b>和 v1.x 的区别（性能全部来自这里）：</b></para>
/// <list type="bullet">
/// <item>旧：开窗后先睡 4 秒，等标签栏再睡 500ms 一轮，
/// 每加一个标签页还要 Ctrl+T→睡 800→Ctrl+L→睡 400→粘贴→睡 1400→回车→睡 1500。
/// 开 3 个标签页硬等十几秒，绝大部分时间在干等。</item>
/// <item>新：全程等"真实状态"——窗口出现了？标签栏就绪了？标签页数涨了？
/// 地址栏拿到焦点了？标题变了（= 导航完成）？一满足就立刻走下一步。</item>
/// </list>
///
/// <para><b>顺带修掉的两个老问题：</b></para>
/// <list type="bullet">
/// <item>中文输入法把路径里的 <c>\</c> 敲成 <c>、</c> → 现在用 Unicode 直送
/// （<see cref="KeyboardInjector.TypeUnicode"/>），不经过输入法。</item>
/// <item>每个标签页都要全格式快照+恢复一次剪贴板 → 现在整轮只做一次。</item>
/// </list>
/// </summary>
public sealed class ExplorerLauncher
{
    public event Action<string>? Log;

    /// <summary>打开一个资源管理器窗口，并把其余目录加成 Tab。</summary>
    /// <param name="folders">要打开的目录，第一个作为初始页，其余各自新标签。</param>
    /// <param name="cancellationToken">取消令牌。</param>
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

        // 记住已经存在的资源管理器窗口：不然会抓到用户早就开着的那个窗口，
        // 把标签页开到别人的窗口里去。
        var knownWindows = Win32.FindCabinetWindows()
            .Select(c => c.Hwnd.ToInt64())
            .ToHashSet();

        var first = valid[0];
        Log?.Invoke($"[1] Starting first explorer: {first}");
        Process.Start(new ProcessStartInfo
        {
            FileName = ExplorerPath,
            Arguments = $"\"{first}\"",
            UseShellExecute = true,
        });

        // 允许我们自己抢前台（Win11 的限制），否则 SetForegroundWindow 会失败。
        Win32.AllowSetForegroundWindow((uint)Process.GetCurrentProcess().Id);

        // 等窗口真的出现（不再盲等 4 秒）。
        Log?.Invoke("[2] Waiting for explorer window to appear...");
        IntPtr hwnd = IntPtr.Zero;
        var windowFound = await Task.Run(() => ExplorerDriver.WaitUntil(
            () =>
            {
                hwnd = ExplorerDriver.FindExplorerWindow(knownWindows);
                return hwnd != IntPtr.Zero;
            },
            ExplorerDriver.WindowAppearTimeoutMs)).ConfigureAwait(true);

        if (!windowFound || hwnd == IntPtr.Zero)
        {
            Log?.Invoke("[ERROR] Could not find CabinetWClass window. Explorer failed to start?");
            return new LaunchResult { Requested = folders.Count, Opened = 0, Skipped = skipped, Failure = LaunchFailure.WindowNotFound };
        }

        Log?.Invoke($"    Window handle: {hwnd}  Title: {ExplorerDriver.GetTitle(hwnd)}");

        // 等标签栏就绪（资源管理器建好标签栏之前，Ctrl+T 会被静默吞掉）。
        //
        // 关键：新窗口是异步初始化的，刚出现时 UIA 还拿不到标签栏（Unknown）。
        // 这时要继续等，**不能**当成“这台机器没有标签栏”，
        // 也不能急着抢前台（窗口还在加载，抢也抢不动）。
        Log?.Invoke("[3] Waiting for tab bar...");
        var tabBarState = await Task.Run(() => ExplorerDriver.WaitForTabBar(hwnd)).ConfigureAwait(true);

        if (tabBarState == ExplorerDriver.TabBarState.NotAvailable)
        {
            Log?.Invoke("    [INFO] This Explorer window has no tab bar (Windows 10?) - folders will open in separate windows.");
        }
        else if (tabBarState == ExplorerDriver.TabBarState.Timeout)
        {
            Log?.Invoke("    [WARN] Tab bar did not appear in time - continuing anyway.");
        }
        else
        {
            Log?.Invoke($"    Tab bar ready ({ExplorerTabBar.CountTabs(hwnd)} tab(s)).");
        }

        // 抢前台（只在还不是前台时抢一次）。
        //
        // 关键：整个开标签页的过程里<b>只能抢一次前台</b>。
        // 反复抢会打断 Explorer 的按键投递（实测第一个标签页经常丢路径）。
        Log?.Invoke("[4] Bringing window to foreground");
        if (ExplorerDriver.BringToForeground(hwnd))
        {
            Log?.Invoke("    OK - explorer is in foreground");
        }
        else
        {
            Log?.Invoke("    [WARN] Explorer NOT in foreground - the new tab may not open correctly.");
        }

        // 剪贴板整轮只快照一次：旧实现每个标签页都来一次，
        // 而全格式快照可能包含大图片，代价很高。
        var savedClipboard = ClipboardService.Capture();
        try
        {
            for (int i = 1; i < valid.Count; i++)
            {
                cancellationToken.ThrowIfCancellationRequested();

                var folder = valid[i];
                Log?.Invoke($"[5.{i}] Adding new Tab: {folder}");

                if (tabBarState == ExplorerDriver.TabBarState.NotAvailable)
                {
                    // 没有标签栏的机器上没法开标签：只能退化成"再开一个窗口"。
                    Log?.Invoke("      [INFO] No tab bar - opening a separate window instead.");
                    Process.Start(new ProcessStartInfo
                    {
                        FileName = ExplorerPath,
                        Arguments = $"\"{folder}\"",
                        UseShellExecute = true,
                    });
                    continue;
                }

                // 开新标签页 + 导航到目标目录。
                //
                // 失败时的策略：**重开一个标签页**，而不是在旧标签页上重试。
                // 原因是旧标签页可能已经处于"输入框没收下粘贴"的坏状态，
                // 在它上面再试多少次都没用；新开一个反而干净。
                var navigated = false;
                for (int attempt = 0; attempt < ExplorerDriver.MaxTabAttempts; attempt++)
                {
                    // 每轮都开一个新标签页（第一轮是正常流程，
                    // 后面的轮次是补救——上一个标签页已经不可用了）。
                    var opened = await Task.Run(
                        () => ExplorerDriver.OpenNewTab(hwnd, Log),
                        cancellationToken).ConfigureAwait(true);

                    if (!opened)
                    {
                        Log?.Invoke("      [WARN] Could not create a new tab - the folder may land in the current tab.");
                    }

                    navigated = await Task.Run(
                        () => ExplorerDriver.NavigateTo(hwnd, folder),
                        cancellationToken).ConfigureAwait(true);

                    if (navigated) break;
                }

                Log?.Invoke(navigated
                    ? $"      Navigated to {folder}"
                    : $"      [WARN] Navigation to {folder} was not confirmed in time.");

                // 等 Explorer 真的闲下来再开下一个标签页。
                // 不等的话，下一个 Ctrl+T 会和本次导航抢输入队列，
                // 结果是最后一张标签页停在“主文件夹”而不是目标目录。
                if (i < valid.Count - 1)
                {
                    await Task.Run(() => ExplorerDriver.WaitUntilIdle(hwnd), cancellationToken).ConfigureAwait(true);
                }
            }
        }
        finally
        {
            // 把用户原来的剪贴板还回去（整轮只还一次）。
            ClipboardService.Restore(savedClipboard);
        }

        // 注意：这里不再抢前台。
        // 流程末尾再抢一次会打断刚刚发出的按键（实测会丢路径）。
        // 窗口在整个流程中一直是前台就够了。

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

    /// <summary>Explorer.exe by absolute path - never resolved through PATH.</summary>
    private static string ExplorerPath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");
}
