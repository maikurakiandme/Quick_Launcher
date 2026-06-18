using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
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

    public async Task LaunchAsync(IReadOnlyList<string> folders)
    {
        if (folders.Count == 0)
        {
            Log?.Invoke("[WARN] No folders configured");
            return;
        }

        Log?.Invoke("Folders to open as Tabs:");
        var valid = new List<string>();
        foreach (var f in folders)
        {
            if (Directory.Exists(f))
            {
                Log?.Invoke($"  [OK]   {f}");
                valid.Add(f);
            }
            else
            {
                Log?.Invoke($"  [MISS] {f}");
            }
        }
        if (valid.Count == 0)
        {
            Log?.Invoke("[ERROR] No valid folders to open");
            return;
        }

        var tabCount = valid.Count - 1;
        Log?.Invoke($"Will open 1 window + {tabCount} new tab(s)");

        // 1. Start first explorer
        var first = valid[0];
        Log?.Invoke($"[1] Starting first explorer: {first}");
        Process.Start(new ProcessStartInfo
        {
            FileName = "explorer.exe",
            Arguments = $"\"{first}\"",
            UseShellExecute = true,
        });

        // 2. Allow foreground
        Win32.AllowSetForegroundWindow((uint)Process.GetCurrentProcess().Id);
        Log?.Invoke($"[2] Waiting {FirstExplorerWaitMs}ms for explorer to load...");
        await Task.Delay(FirstExplorerWaitMs);

        // 3. Find CabinetWClass
        Log?.Invoke("[3] Finding explorer window (CabinetWClass enumeration)...");
        IntPtr hwnd = IntPtr.Zero;
        uint pid = 0;
        string title = "";
        for (int retry = 0; retry < FindWindowMaxRetry; retry++)
        {
            var cabinets = Win32.FindCabinetWindows();
            if (cabinets.Count > 0)
            {
                hwnd = cabinets[0].Hwnd;
                pid = cabinets[0].Pid;
                title = cabinets[0].Title;
                break;
            }
            Log?.Invoke($"    Retry {retry} - no CabinetWClass yet, waiting {FindWindowRetryMs}ms...");
            await Task.Delay(FindWindowRetryMs);
        }
        Log?.Invoke($"    Window handle: {hwnd}  PID: {pid}  Title: {title}");
        if (hwnd == IntPtr.Zero)
        {
            Log?.Invoke("[ERROR] Could not find CabinetWClass window. Explorer failed to start?");
            return;
        }

        // 4. Bring to foreground
        Log?.Invoke("[4] Bringing window to foreground");
        Win32.ShowWindow(hwnd, Win32.SW_RESTORE);
        Win32.BringWindowToTop(hwnd);
        Win32.SetForegroundWindow(hwnd);
        await Task.Delay(ForegroundWaitMs);

        if (Win32.GetForegroundWindow() == hwnd)
            Log?.Invoke("    OK - explorer is in foreground");
        else
            Log?.Invoke("    [WARN] Explorer NOT in foreground. SendKeys may not work. Please click explorer window once.");

        // 5. Add remaining folders as tabs
        for (int i = 1; i < valid.Count; i++)
        {
            var folder = valid[i];
            Log?.Invoke($"[5.{i}] Adding new Tab: {folder}");

            Win32.SetForegroundWindow(hwnd);
            await Task.Delay(RefocusWaitMs);

            Log?.Invoke("      Sending Ctrl+T...");
            SendKeysService.CtrlT();
            await Task.Delay(AfterCtrlTMs);

            Log?.Invoke("      Sending Ctrl+L (focus address bar)...");
            SendKeysService.CtrlL();
            await Task.Delay(AfterCtrlLMs);

            var saved = ClipboardService.SnapshotText();
            try
            {
                ClipboardService.SetText(folder);
                await Task.Delay(AfterPasteMs);
                Log?.Invoke("      Pasting path (Ctrl+V)...");
                SendKeysService.CtrlV();
                await Task.Delay(AfterEnterMs - AfterPasteMs);
            }
            finally
            {
                ClipboardService.Restore(saved);
            }

            Log?.Invoke("      Sending Enter...");
            SendKeysService.Enter();
            await Task.Delay(AfterEnterMs);
        }

        // Final foreground
        Win32.SetForegroundWindow(hwnd);
        Win32.BringWindowToTop(hwnd);

        Log?.Invoke("===== Done =====");
        Log?.Invoke($"Requested: 1 window + {tabCount} new tab(s)");
    }
}
