namespace QuickLauncher.Wpf.Localization;

/// <summary>
/// 界面文案集中管理。
///
/// 当前只提供简体中文，但所有界面文字都必须从这里取，
/// 以后要加英文 / 其他语言时，只需在这里扩展，不要把文案散落到 XAML 和代码里。
///
/// XAML 里用 {x:Static loc:Strings.XXX} 引用（不是硬编码，也不是运行时绑定——
/// 文案是常量，编译期绑定最省心，也不会在设计器里丢字）。
/// </summary>
public static class Strings
{
    // ===== 应用 =====
    /// <summary>产品名：固定叫 Quick Launcher，不翻译。</summary>
    public const string AppTitle = "Quick Launcher";

    /// <summary>内置默认分组的名字（这个分组不允许重命名）。</summary>
    public const string DefaultGroupName = "默认";

    // ===== 主窗口 =====
    public const string GroupLabel = "分组";
    public const string ColumnHeaderPath = "文件夹";
    public const string EmptyFoldersTitle = "还没有文件夹";
    public const string EmptyFoldersHint = "点「添加」选择要打开的目录";

    public const string BtnAdd = "添加";
    public const string BtnRemove = "移除";
    public const string BtnUp = "上移";
    public const string BtnDown = "下移";
    public const string BtnSave = "保存";
    public const string BtnLaunch = "启动";
    public const string BtnStop = "停止";
    public const string BtnNew = "新建";
    public const string BtnRename = "重命名";
    public const string BtnDelete = "删除";
    public const string BtnSettings = "设置";

    // ===== 悬浮提示 =====
    public const string TipSettings = "打开设置";
    public const string TipNewGroup = "新建分组";
    public const string TipRenameGroup = "重命名分组";
    public const string TipDeleteGroup = "删除分组";
    public const string TipDefaultGroup = "默认分组不可重命名";
    public const string TipAddFolder = "添加一个文件夹";
    public const string TipRemoveFolder = "移除选中的文件夹";
    public const string TipFolderList = "拖动条目可调整顺序，双击条目可更换文件夹";
    public const string TipMoveUp = "上移";
    public const string TipMoveDown = "下移";
    public const string TipSave = "保存配置";
    public const string TipLaunch = "打开这些文件夹";
    public const string TipStop = "停止";

    // ===== 对话框 =====
    public const string DlgSelectFolderTitle = "选择文件夹";
    public const string DlgChangeFolderTitle = "更换文件夹";
    public const string DlgNewGroupTitle = "新建分组";
    public const string DlgNewGroupMessage = "给新分组起个名字：";
    public const string DlgRenameGroupTitle = "重命名分组";
    public const string DlgRenameGroupMessage = "把「{0}」重命名为：";
    public const string DlgRemoveGroupTitle = "删除分组";
    public const string DlgRemoveGroupConfirm = "确定删除分组「{0}」及其中的 {1} 个文件夹吗？";
    public const string DlgOk = "确定";
    public const string DlgCancel = "取消";
    public const string DlgDeleteConfirm = "删除";

    // ===== 状态栏 / ViewModel =====
    public const string StatusReady = "就绪。";
    public const string StatusNoConfig = "未找到配置文件，已生成默认分组，点「保存」写入。";
    public const string StatusSeeded = "已生成默认分组（桌面 / 文档 / 下载），点「保存」写入配置。";
    public const string StatusEmptyInvalid = "配置文件为空或格式无效。";
    public const string StatusLoadFailed = "读取失败：{0}";
    public const string StatusLoaded = "已加载 {0} 个分组，当前分组：{1}（{2} 个文件夹）。";
    public const string StatusNoActiveGroup = "当前没有选中的分组。";
    public const string StatusGroupModified = "分组已修改，记得保存。";
    public const string StatusSaved = "已于 {0} 保存。";
    public const string StatusSaveFailed = "保存失败：{0}";
    public const string StatusAdded = "已添加：{0}";
    public const string StatusAddedDuplicate = "已添加（重复路径，会开成多个标签）：{0}";
    public const string StatusRemoved = "已移除：{0}";
    public const string StatusReordered = "顺序已调整，记得保存。";
    public const string StatusPathUpdated = "已更换为：{0}，记得保存。";
    public const string StatusGroupExists = "分组「{0}」已存在。";
    public const string StatusGroupAdded = "已新建分组：{0}";
    public const string StatusCannotRemoveLast = "不能删除最后一个分组。";
    public const string StatusGroupRemoved = "已删除分组：{0}";
    public const string StatusDefaultGroupNotRenamable = "默认分组不能重命名。";
    public const string StatusRenamed = "已重命名：{0} → {1}";
    public const string StatusDone = "完成（分组：{0}）。";
    public const string StatusDoneWithSkipped = "完成（分组：{0}，{1} 个路径不存在或被跳过）。";
    public const string StatusStopped = "已停止。";
    public const string StatusLaunchFailed = "启动失败：{0}";
    public const string StatusLaunchNoFolders = "这个分组里还没有文件夹。";
    public const string StatusLaunchNoValidFolders = "没有可用的目录（路径不存在，或都是网络盘）。";
    public const string StatusLaunchNoWindow = "没能打开资源管理器窗口。";
    public const string StatusExitingSoon = "启动完成，即将退出程序……";
    public const string StatusStopping = "正在停止……";
    public const string StatusAutoLaunched = "已按设置自动打开上次分组。";

    // ===== 设置窗口 =====
    public const string SettingsTitle = "设置";
    public const string SettingsSubtitle = "外观、启动行为与版本更新";
    public const string SectionAppearance = "外观";
    public const string LabelTheme = "主题";
    public const string ThemeSystem = "跟随系统";
    public const string ThemeLight = "浅色";
    public const string ThemeDark = "深色";

    public const string SectionStartup = "启动";
    public const string LabelAutoLaunch = "启动时自动打开上次分组";
    public const string LabelAutoCheckUpdate = "启动时自动检查更新";
    public const string LabelAutoExit = "启动完成后自动退出程序";

    public const string SectionAbout = "关于";
    public const string LabelVersion = "当前版本";
    public const string BtnCheckUpdate = "检查更新";
    public const string BtnReleases = "打开发布页";
    public const string BtnClose = "关闭";

    // ===== 更新 =====
    public const string UpdateIdle = "点击「检查更新」查看是否有新版本。";
    public const string UpdateChecking = "正在检查更新……";
    public const string UpdateUpToDate = "已是最新版本（{0}）。";
    public const string UpdateAvailable = "发现新版本 {0}，准备下载……";
    public const string UpdateDownloading = "正在下载 {0} …… {1}%";
    public const string UpdateVerifying = "正在校验文件完整性……";
    public const string UpdateVerified = "校验通过，准备安装……";
    public const string UpdateInstalling = "正在安装 {0}……";
    public const string UpdateFailed = "更新失败：{0}";
    public const string UpdateNoAsset = "新版本没有提供安装包，请到发布页手动下载。";
    public const string UpdateConfirmInstall = "新版本 {0} 已下载并校验通过，现在安装吗？安装后需要重新启动应用。";
    public const string UpdateNetworkUnavailable = "无法连接 GitHub：{0}";

    // ===== 增量更新 =====
    public const string UpdatePreparingPatch = "准备增量更新：{0}（{1}）";
    public const string UpdateConfirmPatch = "新版本 {0} 已就绪：只需替换 {1} 个文件，共 {2}。应用后会自动重启，确定吗？";
    public const string UpdateApplyingPatch = "正在应用更新……";
    public const string UpdatePatchFallback = "增量更新不可用，改用整包安装。";
    public const string UpdateAlreadyLatest = "程序文件已经是最新，重启后即可生效。";
    public const string UpdateResultOk = "更新已完成。";
    public const string UpdateResultFailed = "上次更新失败：{0}";

    /// <summary>把文案里的 {0} {1} 占位符替换成实际内容。</summary>
    public static string Fmt(string template, params object?[] args)
        => string.Format(System.Globalization.CultureInfo.CurrentCulture, template, args);
}
