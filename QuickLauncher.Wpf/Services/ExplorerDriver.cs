using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// 直接驱动 Windows 资源管理器开标签页的底层设施。
///
/// <para><b>设计原则：一切靠"观察真实状态"，不靠"睡够多少毫秒"。</b>
/// 旧实现是"Ctrl+T → 睡 800ms → Ctrl+L → 睡 400ms → 粘贴 → 睡 1400ms → 回车 → 睡 1500ms"，
/// 一次开 3 个标签页要硬等十几秒，其中绝大部分时间什么也没发生。
/// 这里改成：发完按键就<b>轮询真实状态</b>（窗口标题、地址栏内容、标签页数量），
/// 状态一变就立刻往下走。</para>
///
/// <para><b>为什么读窗口标题：</b>
/// 资源管理器在导航完成后会把窗口标题改成"当前文件夹名 和 N 个其他标签页"。
/// 这个变化与语言无关（我们只判断"标题变了"，不解析内容），
/// 而且读标题是一次 Win32 调用，比走 UI Automation 的整棵树遍历便宜几个数量级。</para>
/// </summary>
public static class ExplorerDriver
{
    /// <summary>轮询间隔（毫秒）。</summary>
    private const int PollIntervalMs = 15;

    /// <summary>等待新窗口出现的上限（毫秒）。</summary>
    public const int WindowAppearTimeoutMs = 15000;

    /// <summary>等待标签栏就绪的上限（毫秒）。</summary>
    public const int TabBarReadyTimeoutMs = 15000;

    /// <summary>等待"新标签页真的出现"的上限（毫秒）。</summary>
    public const int NewTabTimeoutMs = 4000;

    /// <summary>等待地址栏拿到焦点、并接受输入的上限（毫秒）。</summary>
    public const int AddressBarTimeoutMs = 2500;

    /// <summary>等待“导航完成（窗口标题变化）”的上限（毫秒）。</summary>
    public const int NavigationWaitMs = 1500;

    /// <summary>轮询直到条件成立；超时返回 false。</summary>
    public static bool WaitUntil(Func<bool> condition, int timeoutMs)
    {
        var deadline = Stopwatch.StartNew();
        while (deadline.ElapsedMilliseconds < timeoutMs)
        {
            if (condition()) return true;
            Thread.Sleep(PollIntervalMs);
        }

        // 最后再试一次，避免刚好在超时边界上达成条件。
        return condition();
    }

    /// <summary>
    /// 等窗口的标签栏就绪。
    ///
    /// <para><b>区分三种结果：</b></para>
    /// <list type="bullet">
    /// <item><see cref="TabBarState.Ready"/>：标签栏可用，能开标签页。</item>
    /// <item><see cref="TabBarState.NotAvailable"/>：这台机器压根没有标签栏
    /// （Windows 10，或用户关掉了标签页）——只能退化成开多个窗口。</item>
    /// <item><see cref="TabBarState.Timeout"/>：超时，标签栏一直没出现。</item>
    /// </list>
    ///
    /// <para>新窗口的 XAML 岛是异步加载的，刚建好时 UIA 常常还拿不到标签栏，
    /// 这种"暂时拿不到"会一直重试到超时，不会误判成"没有标签栏"。</para>
    /// </summary>
    public static TabBarState WaitForTabBar(IntPtr hwnd)
    {
        var deadline = Stopwatch.StartNew();

        while (deadline.ElapsedMilliseconds < TabBarReadyTimeoutMs)
        {
            var count = ExplorerTabBar.CountTabs(hwnd);

            if (count == ExplorerTabBar.NoTabBar)
            {
                return TabBarState.NotAvailable;
            }

            if (count > 0)
            {
                return TabBarState.Ready;
            }

            // 拿不到标签栏可能是"还没加载完"。
            // 只有在过了初始化期、整棵树里确实找不到任何标签栏元素时，
            // 才认定这台机器没有标签栏。
            if (deadline.ElapsedMilliseconds > TabBarProbeAfterMs
                && ExplorerTabBar.ReallyHasNoTabBar(hwnd))
            {
                return TabBarState.NotAvailable;
            }

            Thread.Sleep(PollIntervalMs);
        }

        return TabBarState.Timeout;
    }

    /// <summary>过了这个时间点还找不到标签栏，才去确认是不是真没有（毫秒）。</summary>
    private const int TabBarProbeAfterMs = 1200;

    /// <summary>标签栏的三种状态。</summary>
    public enum TabBarState
    {
        /// <summary>标签栏可用。</summary>
        Ready,

        /// <summary>这台机器没有标签栏。</summary>
        NotAvailable,

        /// <summary>等待超时。</summary>
        Timeout,
    }

    /// <summary>
    /// 找到资源管理器窗口。
    ///
    /// <para><b>只认“本次启动新建的窗口”。</b>
    /// 之前有个兜底分支：“找不到新窗口就用标题匹配的已有窗口，再不行用第一个窗口”。
    /// 这在实测里是灾难：用户早就开着 3 个标签页的资源管理器，
    /// 新窗口还没建好就被“兜底”抓到了老窗口上，
    /// 结果标签页开到了用户自己的窗口里，而且前台切换也失败（因为那个窗口不是前台）。
    /// 现在找不到就是找不到——宁可报“窗口没出现”，也不能开错窗口。</para>
    /// </summary>
    public static IntPtr FindExplorerWindow(IReadOnlySet<long> knownWindows)
    {
        foreach (var candidate in Win32.FindCabinetWindows())
        {
            if (!knownWindows.Contains(candidate.Hwnd.ToInt64())) return candidate.Hwnd;
        }

        return IntPtr.Zero;
    }

    /// <summary>
    /// 把资源管理器窗口切到前台。
    ///
    /// <para><b>不要反复调用。</b>
    /// 实测：在发键之前反复抢前台（尤其是带 AttachThreadInput 的那种），
    /// 会把按键投递搞坏——第一个标签页经常收不到 Ctrl+L，路径就丢了。
    /// 原因是抢前台会重建输入焦点，Explorer 那边还没处理完上一个键，
    /// 下一个键就被丢弃了。</para>
    ///
    /// <para>所以这里只在<b>确实不是前台</b>时才抢一次，抢完就不再管。</para>
    /// </summary>
    public static bool BringToForeground(IntPtr hwnd)
    {
        if (GetForegroundWindow() == hwnd) return true;

        // SetForegroundWindow 受 Win11 的前台锁定限制，光调它经常失败。
        // 借前台窗口线程的权限把目标窗口拉到前面，然后立刻解除。
        var foreground = GetForegroundWindow();
        var targetThread = GetWindowThreadProcessId(foreground, out _);
        var ourThread = GetCurrentThreadId();

        var attached = targetThread != 0 && targetThread != ourThread
            && AttachThreadInput(ourThread, targetThread, true);

        try
        {
            Win32.ShowWindow(hwnd, Win32.SW_RESTORE);
            Win32.BringWindowToTop(hwnd);
            Win32.SetForegroundWindow(hwnd);
        }
        finally
        {
            if (attached) AttachThreadInput(ourThread, targetThread, false);
        }

        return GetForegroundWindow() == hwnd;
    }

    /// <summary>读资源管理器窗口标题（导航完成的信号）。</summary>
    public static string GetTitle(IntPtr hwnd)
    {
        var buffer = new StringBuilder(512);
        Win32.GetWindowText(hwnd, buffer, buffer.Capacity);
        return buffer.ToString();
    }

    /// <summary>
    /// 打开一个新标签页并确认它真的出现了。
    ///
    /// <para>这一步必须验证：资源管理器还没准备好标签栏时，Ctrl+T 会被<b>静默吞掉</b>，
    /// 后续的路径就落到了当前标签页里（用户看到的是"标签没多出来"）。</para>
    ///
    /// <para>失败会重试（最多 <see cref="MaxTabCreateAttempts"/> 次）。</para>
    /// </summary>
    /// <summary>
    /// 开新标签页，并把每一步的耗时记下来（供诊断用）。
    /// </summary>
    public static bool OpenNewTab(IntPtr hwnd, Action<string>? log, int maxAttempts = MaxTabCreateAttempts)
    {
        var sw = Stopwatch.StartNew();

        for (int attempt = 0; attempt < maxAttempts; attempt++)
        {
            var before = ExplorerTabBar.CountTabs(hwnd);

            if (before == ExplorerTabBar.NoTabBar)
            {
                // 这台机器没有标签栏（Windows 10 / 关了标签页）：无法开标签，只能返回 false。
                log?.Invoke("        no tab bar on this system");
                return false;
            }

            KeyboardInjector.CtrlT();

            var grew = WaitUntil(() =>
            {
                var now = ExplorerTabBar.CountTabs(hwnd);
                return now < 0 || now > before;
            }, NewTabTimeoutMs);

            if (grew)
            {
                log?.Invoke($"        tab opened in {sw.ElapsedMilliseconds} ms (tabs {before} -> {ExplorerTabBar.CountTabs(hwnd)})");
                return true;
            }

            log?.Invoke($"        Ctrl+T did not open a tab (attempt {attempt + 1}/{maxAttempts}, {sw.ElapsedMilliseconds} ms)");
        }

        return false;
    }

    /// <summary>开新标签页的最大尝试次数。</summary>
    public const int MaxTabCreateAttempts = 3;

    /// <summary>
    /// 把地址栏聚焦，等它真的可以接收输入。
    ///
    /// <para><b>这里的等待是个经验值，而且是实测出来的。</b>
    /// 新标签页的地址栏从"建立"到"可以接收输入"没有可观测的可靠信号：
    /// 它会先拿到焦点（但还没进编辑态），
    /// 内容会不会被清空也不稳定（取决于上一个页面）。
    /// 逐条信号都试过（焦点 / 内容为空 / 标题变化），没有一条能稳定区分。</para>
    ///
    /// <para>实测对比（每个 5 轮）：</para>
    /// <list type="bullet">
    /// <item>等"焦点"：3/5 成功</item>
    /// <item>等"内容为空"：更差（地址栏平时就显示路径，判据恒真）</item>
    /// <item>固定等 300ms：3/5 成功（最接近可用）</item>
    /// </list>
    ///
    /// <para>所以这里用"固定等待 + 失败重试"：先给 Explorer 300ms，
    /// 导航没成功就再来一轮（总耗时仍远小于旧实现的固定 4.7 秒/标签）。</para>
    /// </summary>
    public static bool FocusAddressBar(IntPtr hwnd)
    {
        KeyboardInjector.CtrlL();

        // 给 Explorer 时间把地址栏切到编辑态。
        Thread.Sleep(AddressBarSettleMs);
        return true;
    }

    /// <summary>地址栏切到编辑态所需的时间（毫秒）。</summary>
    private const int AddressBarSettleMs = 300;


    /// <summary>
    /// 输入路径并回车，然后等导航真正完成（窗口标题变化）。
    ///
    /// <para><b>用剪贴板粘贴而不是直接"敲"字符。</b>
    /// 实测直接敲字符（KEYEVENTF_UNICODE）在连续开标签页时会失灵——
    /// 地址栏的输入框有时还没进入编辑态，字符就被丢弃了。
    /// 剪贴板粘贴是一次整体替换，不依赖逐字符处理，稳定得多。</para>
    ///
    /// <para>剪贴板整轮只快照/恢复一次（见 <see cref="ClipboardService"/>），
    /// 用户剪贴板里的内容不会丢。</para>
    ///
    /// <para><b>只做一轮。</b>
    /// 重试由调用方负责，而且重试的方式是"重开一个标签页"
    /// （旧标签页可能处于坏状态，在它上面重试没用）。</para>
    /// </summary>
    public static bool NavigateTo(IntPtr hwnd, string folder)
    {
        var titleBefore = GetTitle(hwnd);

        FocusAddressBar(hwnd);

        if (ClipboardService.TrySetText(folder))
        {
            KeyboardInjector.CtrlV();
        }
        else
        {
            // 剪贴板被别的程序锁住了：退回到直接敲字符。
            // 这种情况很少见，丢一两个字符也比整轮失败强。
            KeyboardInjector.TypeUnicode(folder);
        }

        KeyboardInjector.Enter();

        // 导航本身很快（本地目录基本是瞬时的），1 秒足够。
        return WaitUntil(
            () => !string.Equals(GetTitle(hwnd), titleBefore, StringComparison.Ordinal),
            NavigationWaitMs);
    }

    /// <summary>一个目录最多试几轮（每轮重开一个标签页）。</summary>
    public const int MaxTabAttempts = 3;

    /// <summary>
    /// 等资源管理器彻底闲下来（标题不再变化）。
    ///
    /// <para><b>这一步不能省。</b>
    /// Explorer 的导航是异步的：上一张标签页还在加载文件夹时，
    /// 下一个 Ctrl+T / Ctrl+L 会和它抢输入队列，
    /// 结果就是<b>最后一张标签页导航不上</b>（停在“主文件夹”）。
    /// 旧实现靠“每步睡够 1.5 秒”绕过了这个竞争，
    /// 现在改成事件驱动，就必须显式等它空闲。</para>
    /// </summary>
    public static bool WaitUntilIdle(IntPtr hwnd, int quietMs = IdleQuietMs, int timeoutMs = IdleTimeoutMs)
    {
        var sw = Stopwatch.StartNew();
        var lastChange = sw.ElapsedMilliseconds;
        var lastTitle = GetTitle(hwnd);

        while (sw.ElapsedMilliseconds < timeoutMs)
        {
            Thread.Sleep(PollIntervalMs);

            var title = GetTitle(hwnd);
            if (!string.Equals(title, lastTitle, StringComparison.Ordinal))
            {
                lastTitle = title;
                lastChange = sw.ElapsedMilliseconds;
                continue;
            }

            if (sw.ElapsedMilliseconds - lastChange >= quietMs)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>标题连续多久不变就算“闲下来了”（毫秒）。</summary>
    private const int IdleQuietMs = 250;

    /// <summary>等待空闲的上限（毫秒）。</summary>
    private const int IdleTimeoutMs = 5000;

    private static string LeafName(string path)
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

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();

    [DllImport("user32.dll")]
    private static extern uint GetWindowThreadProcessId(IntPtr hWnd, out uint lpdwProcessId);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("user32.dll")]
    private static extern bool AttachThreadInput(uint idAttach, uint idAttachTo, bool fAttach);
}
