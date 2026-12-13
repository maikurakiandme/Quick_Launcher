using System.IO;
using System.Threading;
using QuickLauncher.Wpf.Services;
using Xunit;

namespace QuickLauncher.Tests;

public sealed class PathRulesTests
{
    [Theory]
    [InlineData(@"\\server\share")]
    [InlineData("//server/share")]
    public void Rejects_network_paths(string path) => Assert.True(PathRules.IsNetworkPath(path));

    [Theory]
    [InlineData(@"C:\Users\me\Desktop")]
    [InlineData(@"D:\work")]
    public void Accepts_local_paths(string path) => Assert.False(PathRules.IsNetworkPath(path));

    [Theory]
    [InlineData(@"relative\path")]
    [InlineData("")]
    [InlineData("   ")]
    public void Rejects_unusable_paths(string path) => Assert.False(PathRules.IsUsablePath(path));

    [Fact]
    public void Accepts_absolute_local_paths() => Assert.True(PathRules.IsUsablePath(@"C:\Users\me\Desktop"));
}

/// <summary>
/// The launcher pastes into the clipboard, so it must give the user's own
/// clipboard content back - files and images included.
/// </summary>
public sealed class ClipboardServiceTests
{
    private static void RunSta(Action action)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { action(); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure is not null) throw failure;
    }

    /// <summary>
    /// 写剪贴板：别的程序可能正占着剪贴板（ExternalException），
    /// 重试几次再放弃——不然测试会随机红。
    /// </summary>
    private static void SetClipboardText(string text)
    {
        for (int i = 0; i < 10; i++)
        {
            try
            {
                System.Windows.Clipboard.SetText(text);
                return;
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                Thread.Sleep(100);
            }
        }
        System.Windows.Clipboard.SetText(text);
    }

    [Fact]
    public void Restores_text()
    {
        RunSta(() =>
        {
            SetClipboardText("my-secret-text");
            var snapshot = ClipboardService.Capture();
            SetClipboardText("C:\\some\\path");
            ClipboardService.Restore(snapshot);
            Assert.Equal("my-secret-text", System.Windows.Clipboard.GetText());
        });
    }

    [Fact]
    public void Restores_a_copied_file_list()
    {
        RunSta(() =>
        {
            var files = new System.Collections.Specialized.StringCollection
            {
                @"C:\Windows\System32\notepad.exe",
                @"C:\Windows\System32\drivers\etc\hosts",
            };
            var data = new System.Windows.DataObject();
            data.SetFileDropList(files);
            System.Windows.Clipboard.SetDataObject(data, copy: true);

            var snapshot = ClipboardService.Capture();
            System.Windows.Clipboard.SetText("C:\\some\\path");
            ClipboardService.Restore(snapshot);

            var restored = System.Windows.Clipboard.GetDataObject();
            var fileDrop = restored?.GetData("FileDrop") as string[];
            Assert.NotNull(fileDrop);
            Assert.Equal(2, fileDrop!.Length);
        });
    }

    [Fact]
    public void Leaves_an_empty_clipboard_empty()
    {
        RunSta(() =>
        {
            System.Windows.Clipboard.Clear();
            var snapshot = ClipboardService.Capture();
            System.Windows.Clipboard.SetText("C:\\some\\path");
            ClipboardService.Restore(snapshot);

            var restored = System.Windows.Clipboard.GetDataObject();
            var formats = restored?.GetFormats(autoConvert: false) ?? Array.Empty<string>();
            Assert.Empty(formats);
        });
    }
}
