using System;
using System.Runtime.InteropServices;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// 调用 DWM 接口，把窗口装饰成 Windows 11 的样子：圆角 + 沉浸式深色标题栏。
///
/// 关于 Mica 背景：**本项目刻意不开**。
/// WPF 的透明窗口（Background=Transparent）在绘制圆角矩形时会产生 1px 的白色描边
/// （WPF 在透明表面上做抗锯齿的已知渲染瑕疵），深色主题下非常明显。
/// 因此窗口统一使用 Fluent 的分层纯色背景（SolidBackgroundFillColorBase），
/// 圆角与深色标题栏照常保留。
///
/// 如果以后要重新尝试 Mica，先把卡片背景改成「外层透明 + 内层填充」的结构，
/// 并在深色主题下逐像素检查边缘。
/// </summary>
internal static class DwmHelper
{
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_USE_IMMERSIVE_DARK_MODE_OLD = 19;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;

    private const int DWMWCP_ROUND = 2;

    [DllImport("dwmapi.dll", SetLastError = true)]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    /// <summary>窗口圆角（Windows 11）。失败时返回 false。</summary>
    public static bool TrySetRoundedCorners(IntPtr hwnd)
    {
        var value = DWMWCP_ROUND;
        return DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref value, sizeof(int)) == 0;
    }

    /// <summary>沉浸式深色标题栏（Windows 11 用 20，Windows 10 用 19）。</summary>
    public static bool TrySetDarkTitleBar(IntPtr hwnd, bool dark)
    {
        var value = dark ? 1 : 0;
        if (DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref value, sizeof(int)) == 0)
            return true;

        // Windows 10 1809 - 2004 用的是另一个属性号。
        return DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE_OLD, ref value, sizeof(int)) == 0;
    }
}
