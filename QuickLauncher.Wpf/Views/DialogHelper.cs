using System.Linq;
using System.Windows;
using Application = System.Windows.Application;

namespace QuickLauncher.Wpf.Views;

/// <summary>
/// 对话框的统一入口：负责找到宿主窗口 + 弹出本应用风格的对话框。
///
/// ViewModel 不直接 new Window，统一走这里，方便以后统一换壳。
/// </summary>
public static class DialogHelper
{
    /// <summary>弹出输入框；用户取消或输入为空时返回 null。</summary>
    public static string? ShowInput(string title, string message, string defaultText = "")
    {
        var dialog = new TextInputDialog
        {
            Owner = GetOwner(),
            Message = message,
        };
        dialog.DialogTitle = title;
        dialog.InputText = defaultText;

        return dialog.ShowDialog() == true ? dialog.ResultText : null;
    }

    /// <summary>弹出确认框；用户确认返回 true。</summary>
    public static bool ShowConfirm(string title, string message, string confirmText)
    {
        var dialog = new ConfirmDialog
        {
            Owner = GetOwner(),
            Message = message,
        };
        dialog.DialogTitle = title;
        dialog.ConfirmText = confirmText;

        return dialog.ShowDialog() == true;
    }

    /// <summary>宿主窗口：优先当前激活的窗口，否则用主窗口。</summary>
    private static Window? GetOwner()
    {
        var app = Application.Current;
        if (app is null) return null;

        var active = app.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive);
        return active ?? app.MainWindow;
    }
}
