using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// Clipboard access that does not destroy the user's data.
///
/// Why this is not "just Clipboard.SetText": the launcher pastes folder paths
/// into Explorer's address bar, which means it overwrites whatever the user
/// had in the clipboard. A plain text snapshot loses file-drop lists, images
/// and other formats permanently. This class captures every format it can
/// (eagerly, before we overwrite anything) and restores it afterwards.
/// </summary>
public static class ClipboardService
{
    private const int MaxRetries = 10;
    private const int RetryDelayMs = 150;

    /// <summary>Clipboard content captured before we touched it.</summary>
    public sealed class Snapshot
    {
        public System.Windows.DataObject? Data { get; init; }
        public string? Text { get; init; }
        public bool HadContent { get; init; }
    }

    /// <summary>
    /// Capture the current clipboard. Every format is copied eagerly, because
    /// the original COM data object dies as soon as we overwrite the clipboard.
    /// </summary>
    public static Snapshot Capture()
    {
        try
        {
            var source = System.Windows.Clipboard.GetDataObject();
            if (source is null) return new Snapshot();

            var copy = new System.Windows.DataObject();
            var captured = false;

            foreach (var format in source.GetFormats(autoConvert: false))
            {
                try
                {
                    var data = source.GetData(format, autoConvert: false);
                    if (data is null) continue;
                    copy.SetData(format, data);
                    captured = true;
                }
                catch
                {
                    // Some formats (OLE objects, streams) cannot be copied.
                    // Skipping them is better than losing the whole snapshot.
                }
            }

            string? text = null;
            try
            {
                if (System.Windows.Clipboard.ContainsText()) text = System.Windows.Clipboard.GetText();
            }
            catch
            {
                // Ignore - text is only a fallback for the copy above.
            }

            return new Snapshot
            {
                Data = captured ? copy : null,
                Text = text,
                HadContent = captured || text is not null,
            };
        }
        catch
        {
            return new Snapshot();
        }
    }

    /// <summary>Restore a snapshot. Leaves the clipboard empty if it was empty.</summary>
    public static void Restore(Snapshot? snapshot)
    {
        if (snapshot is null) return;

        if (snapshot.Data is not null)
        {
            if (TryClipboardAction(() => System.Windows.Clipboard.SetDataObject(snapshot.Data, copy: true))) return;
        }

        if (snapshot.Text is not null)
        {
            if (TryClipboardAction(() => System.Windows.Clipboard.SetText(snapshot.Text))) return;
        }

        if (!snapshot.HadContent)
        {
            // The clipboard was empty before we pasted a path - do not leave
            // our path sitting in it.
            TryClipboardAction(System.Windows.Clipboard.Clear);
        }
    }

    /// <summary>
    /// Set text with retry: another process may hold the clipboard open.
    /// Returns false instead of throwing - the caller can fall back to typing.
    /// </summary>
    public static bool TrySetText(string text)
    {
        return TryClipboardAction(() => System.Windows.Clipboard.SetText(text));
    }

    /// <summary>
    /// Run a clipboard action, retrying on the transient COM errors that
    /// happen when another process has the clipboard open.
    /// </summary>
    private static bool TryClipboardAction(Action action)
    {
        for (int attempt = 0; ; attempt++)
        {
            try
            {
                action();
                return true;
            }
            catch (COMException) when (attempt < MaxRetries)
            {
                Thread.Sleep(RetryDelayMs);
            }
            catch (ExternalException) when (attempt < MaxRetries)
            {
                Thread.Sleep(RetryDelayMs);
            }
            catch
            {
                return false;
            }
        }
    }
}
