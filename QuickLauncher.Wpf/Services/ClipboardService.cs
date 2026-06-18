using System;

namespace QuickLauncher.Wpf.Services;

public static class ClipboardService
{
    public static string? SnapshotText()
    {
        try
        {
            return System.Windows.Clipboard.ContainsText()
                ? System.Windows.Clipboard.GetText()
                : null;
        }
        catch
        {
            return null;
        }
    }

    public static void SetText(string text)
    {
        System.Windows.Clipboard.SetText(text);
    }

    public static void Restore(string? original)
    {
        if (original is null) return;
        try { System.Windows.Clipboard.SetText(original); } catch { }
    }
}
