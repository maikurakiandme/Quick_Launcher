namespace QuickLauncher.Wpf.Services;

/// <summary>一次启动失败的原因。</summary>
public enum LaunchFailure
{
    /// <summary>没有失败。</summary>
    None = 0,

    /// <summary>分组里一个文件夹都没有。</summary>
    NoFolders,

    /// <summary>路径全都不存在，或者全是网络盘（网络盘是有意跳过的）。</summary>
    NoValidFolders,

    /// <summary>explorer 起来了，但没找到它的窗口（Tab 无处可加）。</summary>
    WindowNotFound,
}

/// <summary>
/// 一次启动的结果。
///
/// ExplorerLauncher 以前只写日志、不返回任何东西，调用方无法区分
/// 「全部搞定」和「一个窗口都没打开」——自动退出必须知道这个区别，
/// 否则失败时程序一关，用户连错都看不到。
/// </summary>
public sealed class LaunchResult
{
    /// <summary>请求打开的文件夹总数。</summary>
    public int Requested { get; init; }

    /// <summary>实际打开（作为 Tab 打开）的文件夹数。</summary>
    public int Opened { get; init; }

    /// <summary>被跳过的文件夹数（路径不存在 / 不是绝对路径 / 网络盘）。</summary>
    public int Skipped { get; init; }

    /// <summary>失败原因；None 表示没失败。</summary>
    public LaunchFailure Failure { get; init; } = LaunchFailure.None;

    /// <summary>这次启动到底成没成。</summary>
    public bool Succeeded => Failure == LaunchFailure.None && Opened > 0;
}

/// <summary>
/// 自动退出的判定规则。
///
/// 单独拎成一个小类，是为了能在单元测试里覆盖它——
/// 这条规则错了的后果是「失败时程序自己关了，用户还不知道出了什么事」。
/// </summary>
public static class AutoExitPolicy
{
    /// <summary>
    /// 该不该在这次启动结束后退出程序。
    ///
    /// 只有「用户开了这个选项」且「这次启动真的成功」时才退出。
    /// 失败或被用户中止都必须把窗口留着。
    /// </summary>
    public static bool ShouldExit(bool autoExitEnabled, LaunchResult? result)
        => autoExitEnabled && result is not null && result.Succeeded;
}
