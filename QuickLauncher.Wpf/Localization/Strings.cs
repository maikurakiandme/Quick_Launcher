namespace QuickLauncher.Wpf.Localization;

/// <summary>
/// 界面文案集中管理。
///
/// 当前只提供简体中文，但所有界面文字都必须从这里取，
/// 以后要加英文 / 其他语言时，只需在这里扩展，不要把文案散落到 XAML 和代码里。
/// </summary>
public static class Strings
{
    // ===== 应用 =====
    public const string AppTitle = "快速启动器";
    public const string AppTitleFull = "Quick Launcher";

    // ===== 主窗口 =====
    public const string HeaderFolders = "要打开为标签页的文件夹";
    public const string GroupLabel = "分组";
    public const string ColumnHeaderPath = "路径";
    public const string StatusPrefix = "状态";
    public const string ConfigPrefix = "配置";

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

    // ===== 对话框 =====
    public const string DlgSelectFolderTitle = "选择文件夹";
    public const string DlgNewGroupTitle = "新建分组";
    public const string DlgRenameGroupTitle = "重命名分组";
    public const string DlgNewGroupPrompt = "新分组名称：";
    public const string DlgRemoveGroupTitle = "删除分组";
    public const string DlgRemoveGroupConfirm = "确定删除分组「{0}」及其中的 {1} 个文件夹吗？";

    // ===== 状态栏 / ViewModel =====
    public const string StatusReady = "就绪。";
    public const string StatusNoConfig = "未找到配置文件，点「添加」开始。";
    public const string StatusEmptyInvalid = "配置文件为空或格式无效。";
    public const string StatusLoadFailed = "读取失败：{0}";
    public const string StatusLoaded = "已加载 {0} 个分组，当前分组：{1}（{2} 个文件夹）。";
    public const string StatusNoActiveGroup = "当前没有选中的分组。";
    public const string StatusGroupModified = "分组已修改，记得保存。";
    public const string StatusSaved = "已于 {0} 保存。";
    public const string StatusSaveFailed = "保存失败：{0}";
    public const string StatusAlreadyInGroup = "这个文件夹已经在当前分组里了。";
    public const string StatusAdded = "已添加：{0}";
    public const string StatusRemoved = "已移除：{0}";
    public const string StatusGroupExists = "分组「{0}」已存在。";
    public const string StatusGroupAdded = "已新建分组：{0}";
    public const string StatusCannotRemoveLast = "不能删除最后一个分组。";
    public const string StatusGroupRemoved = "已删除分组：{0}";
    public const string StatusRenamed = "已重命名：{0} → {1}";
    public const string StatusDone = "完成（分组：{0}）。";
    public const string StatusStopped = "已停止。";
    public const string StatusLaunchFailed = "启动失败：{0}";
    public const string StatusStopping = "正在停止……";
    public const string StatusAutoLaunched = "已按设置自动打开上次分组。";

    // ===== 设置窗口 =====
    public const string SettingsTitle = "设置";
    public const string SectionAppearance = "外观";
    public const string LabelTheme = "主题";
    public const string ThemeSystem = "跟随系统";
    public const string ThemeLight = "浅色";
    public const string ThemeDark = "深色";

    public const string SectionStartup = "启动";
    public const string LabelAutoLaunch = "启动时自动打开上次分组";
    public const string LabelAutoCheckUpdate = "启动时自动检查更新";

    public const string SectionFiles = "文件";
    public const string LabelConfigPath = "配置文件位置";
    public const string BtnOpenFolder = "打开所在文件夹";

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

    /// <summary>把文案里的 {0} {1} 占位符替换成实际内容。</summary>
    public static string Fmt(string template, params object?[] args)
        => string.Format(System.Globalization.CultureInfo.CurrentCulture, template, args);
}
