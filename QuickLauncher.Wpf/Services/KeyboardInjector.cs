using System;
using System.Runtime.InteropServices;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// 直接向系统注入按键（SendInput），替代 WinForms 的 <c>SendKeys.SendWait</c>。
///
/// <para><b>为什么不用 SendKeys：</b>
/// SendKeys 属于 WinForms，为了用它就得把整个 WinForms 拖进发布产物
/// （+25MB），而且它内部是"模拟按键 + 等待消息循环"，延迟高、还依赖
/// 目标窗口的前台焦点。SendInput 直接往系统输入队列里塞事件，
/// 既没有额外依赖，也快一个数量级。</para>
///
/// <para><b>为什么还能顺带治好「\ 变成 、」的老毛病：</b>
/// 中文输入法会拦截普通按键，把 <c>\</c> 敲成 <c>、</c>。
/// 但 SendInput 支持 <c>KEYEVENTF_UNICODE</c>：直接投递 Unicode 字符，
/// 完全绕过输入法，也绕过键盘布局。所以路径可以直接"打"进去，
/// 不再需要靠剪贴板中转。</para>
/// </summary>
public static class KeyboardInjector
{
    private const uint InputKeyboard = 1;
    private const uint KeyEventKeyUp = 0x0002;
    private const uint KeyEventUnicode = 0x0004;

    private const ushort VK_CONTROL = 0x11;
    private const ushort VK_L = 0x4C;
    private const ushort VK_T = 0x54;
    private const ushort VK_V = 0x56;
    private const ushort VK_RETURN = 0x0D;

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int dx, dy;
        public uint mouseData, dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort wVk, wScan;
        public uint dwFlags, time;
        public IntPtr dwExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct HardwareInput
    {
        public uint uMsg;
        public ushort wParamL, wParamH;
    }

    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput mi;
        [FieldOffset(0)] public KeyboardInput ki;
        [FieldOffset(0)] public HardwareInput hi;
    }

    // 必须是 40 字节（x64）：INPUT 联合体按最大的 MOUSEINPUT 布局。
    // 写成 32 字节时 SendInput 会静默失败——这个坑踩过一次。
    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint type;
        public InputUnion u;
    }

    [DllImport("user32.dll", SetLastError = true)]
    private static extern uint SendInput(uint nInputs, Input[] inputs, int cbSize);

    /// <summary>Ctrl+T：新建一个资源管理器标签页。</summary>
    public static void CtrlT() => SendChord(VK_T);

    /// <summary>Ctrl+L：把焦点移到地址栏。</summary>
    public static void CtrlL() => SendChord(VK_L);

    /// <summary>Ctrl+V：粘贴。</summary>
    public static void CtrlV() => SendChord(VK_V);

    /// <summary>回车：确认导航。</summary>
    public static void Enter() => Tap(VK_RETURN);

    /// <summary>
    /// 以 Unicode 方式"敲"一串字符。
    ///
    /// 走 <c>KEYEVENTF_UNICODE</c>：事件里直接带字符码，
    /// 输入法和键盘布局都插不上手，所以 <c>C:\Users\...</c> 里的反斜杠
    /// 不会再变成顿号。
    /// </summary>
    public static void TypeUnicode(string text)
    {
        if (string.IsNullOrEmpty(text)) return;

        var inputs = new Input[text.Length * 2];
        for (int i = 0; i < text.Length; i++)
        {
            inputs[i * 2] = MakeUnicode(text[i], up: false);
            inputs[i * 2 + 1] = MakeUnicode(text[i], up: true);
        }

        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
    }

    private static void SendChord(ushort virtualKey)
    {
        var inputs = new[]
        {
            MakeKey(VK_CONTROL, up: false),
            MakeKey(virtualKey, up: false),
            MakeKey(virtualKey, up: true),
            MakeKey(VK_CONTROL, up: true),
        };

        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
    }

    private static void Tap(ushort virtualKey)
    {
        var inputs = new[]
        {
            MakeKey(virtualKey, up: false),
            MakeKey(virtualKey, up: true),
        };

        SendInput((uint)inputs.Length, inputs, Marshal.SizeOf<Input>());
    }

    private static Input MakeKey(ushort virtualKey, bool up)
    {
        return new Input
        {
            type = InputKeyboard,
            u = new InputUnion
            {
                ki = new KeyboardInput
                {
                    wVk = virtualKey,
                    dwFlags = up ? KeyEventKeyUp : 0u,
                },
            },
        };
    }

    private static Input MakeUnicode(char c, bool up)
    {
        return new Input
        {
            type = InputKeyboard,
            u = new InputUnion
            {
                ki = new KeyboardInput
                {
                    wScan = c,
                    dwFlags = KeyEventUnicode | (up ? KeyEventKeyUp : 0u),
                },
            },
        };
    }
}
