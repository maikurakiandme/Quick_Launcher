using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Microsoft.Win32;
using QuickLauncher.Wpf.Localization;
using QuickLauncher.Wpf.Models;
using QuickLauncher.Wpf.Services;
using QuickLauncher.Wpf.Views;

namespace QuickLauncher.Wpf.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    // Resolve folders.json at startup. Prefer the exe's own directory, then
    // walk upward so F5 / Debug / Release / publish all share ONE file. The
    // resolved path is cached and used for both Load and Save, so writes
    // always land in the same place reads came from.
    private readonly string _configPath;

    /// <summary>Shipped sample config - never written to (see <see cref="SaveTargetPath"/>).</summary>
    private const string ExampleFileName = ConfigLocator.ExampleFileName;

    /// <summary>
    /// Decide which config file to use.
    /// Order: the exe's own folder, then upward for the user's config, then
    /// upward for the shipped sample (fresh clone has no folders.json).
    /// </summary>
    public static string ResolveConfigPath(string baseDirectory)
        => ConfigLocator.ResolveConfigPath(baseDirectory);

    private static string? FindUpward(string baseDirectory, string fileName)
        => ConfigLocator.FindUpward(baseDirectory, fileName);

    private static readonly JsonSerializerOptions JsonReadOpts = new()
    {
        // Case-insensitive read kept for forward-compat with any existing on-disk
        // files written before [JsonPropertyName] was added to FolderItem.Path.
        // NOTE: the actual deserialization of ObservableCollection<FolderItem>
        // works only when FolderGroup.Folders has a public setter - see the
        // models' notes. init-only getters return 0 items under case-insensitive
        // read (dotnet/runtime quirk; verified on net8.0).
        PropertyNameCaseInsensitive = true,
        Converters = { new FolderItemConverter() },
    };

    private static readonly JsonSerializerOptions JsonWriteOpts = new()
    {
        WriteIndented = true,
        // Defense in depth: even if a future Model forgets [JsonPropertyName],
        // the written file uses v3's lowercase field names instead of the
        // default PascalCase. Matches the schema documented in AGENTS.md.
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // Write real Chinese characters instead of \uXXXX escapes, so the
        // config stays hand-editable.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new FolderItemConverter() },
    };

    // All groups (ComboBox binds here)
    public ObservableCollection<FolderGroup> Groups { get; } = new();

    // DataGrid binds to this - proxy that points to ActiveGroup.Folders
    public ObservableCollection<FolderItem> Folders { get; } = new();

    /// <summary>
    /// 当前分组能不能重命名。
    ///
    /// 默认分组（名字是「默认」）不允许重命名——它是程序自带的锚点，
    /// 改名后用户就找不到「回到默认配置」的入口了。
    /// </summary>
    public bool CanRenameGroup => ActiveGroup != null && !IsDefaultGroup(ActiveGroup);

    /// <summary>重命名按钮的悬浮提示。</summary>
    public string RenameGroupToolTip => CanRenameGroup ? Strings.TipRenameGroup : Strings.TipDefaultGroup;

    /// <summary>是否为内置的默认分组。</summary>
    public static bool IsDefaultGroup(FolderGroup group)
        => string.Equals(group.Name, Strings.DefaultGroupName, StringComparison.Ordinal);

    /// <summary>当前选中的文件夹（工具栏按钮通过它取操作对象）。</summary>
    private FolderItem? _selectedFolder;
    public FolderItem? SelectedFolder
    {
        get => _selectedFolder;
        set
        {
            if (SetField(ref _selectedFolder, value))
                RaiseCanExecuteChangedForFolderCommands();
        }
    }

    /// <summary>列表为空时显示占位提示。</summary>
    public Visibility EmptyStateVisibility => Folders.Count == 0 ? Visibility.Visible : Visibility.Collapsed;

    private FolderGroup? _activeGroup;
    public FolderGroup? ActiveGroup
    {
        get => _activeGroup;
        set
        {
            if (SetField(ref _activeGroup, value))
            {
                SyncFoldersProxy();
                Raise(nameof(CanRenameGroup));
                Raise(nameof(RenameGroupToolTip));
                RaiseCanExecuteChangedForFolderCommands();
            }
        }
    }

    private string _status = Strings.StatusReady;
    public string Status
    {
        get => _status;
        set => SetField(ref _status, value);
    }

    /// <summary>
    /// 状态提示是否可见：只在真的有反馈时才出现，过几秒自动消失。
    ///
    /// 用 Visibility 类型而不是 bool：WPF 不会把 bool 自动转成 Visibility，
    /// 直接绑 bool 会绑定失败 → Visibility 保持默认的 Visible → 提示条永远显示。
    /// </summary>
    private Visibility _statusVisibility = Visibility.Collapsed;
    public Visibility StatusVisibility
    {
        get => _statusVisibility;
        private set => SetField(ref _statusVisibility, value);
    }

    /// <summary>状态提示自动隐藏的计时器。</summary>
    private readonly DispatcherTimer _statusTimer;

    /// <summary>
    /// 显示一条状态提示（界面上是一块浮在列表左下角的小提示条）。
    /// </summary>
    /// <param name="message">提示文案。</param>
    /// <param name="sticky">true = 需要用户注意，不自动消失（出错时用）。</param>
    private void ShowStatus(string message, bool sticky = false)
    {
        Status = message;
        StatusVisibility = Visibility.Visible;
        _statusTimer.Stop();
        if (!sticky) _statusTimer.Start();
    }

    /// <summary>
    /// 给外部（窗口）用的：显示一条状态提示。
    /// </summary>
    public void Notify(string message, bool sticky = false) => ShowStatus(message, sticky);

    private bool _isBusy;
    public bool IsBusy
    {
        get => _isBusy;
        set
        {
            if (SetField(ref _isBusy, value))
                RaiseCanExecuteChangedForFolderCommands();
        }
    }

    public RelayCommand AddCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand MoveUpCommand { get; }
    public RelayCommand MoveDownCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand LaunchCommand { get; }
    public RelayCommand AddGroupCommand { get; }
    public RelayCommand RemoveGroupCommand { get; }
    public RelayCommand RenameGroupCommand { get; }
    public RelayCommand StopCommand { get; }

    private CancellationTokenSource? _launchCts;
    private readonly List<FolderGroup> _subscribedGroups = new();
    private readonly PropertyChangedEventHandler _groupChangedHandler;

    /// <summary>启动成功后延迟多久退出程序（毫秒）。</summary>
    public const int AutoExitDelayMs = 1500;

    /// <summary>
    /// 该退出程序了。
    ///
    /// ViewModel 不直接调 Application.Shutdown（那是窗口层的事），
    /// 由 MainWindow 订阅这个事件后执行。
    /// </summary>
    public event Action? AutoExitRequested;

    /// <summary>Log file next to the config - helps when users report problems.</summary>
    private string LogFilePath => Path.Combine(
        Path.GetDirectoryName(_configPath) ?? AppContext.BaseDirectory, "quicklauncher.log");

    /// <summary>Parameterless constructor - required by the XAML loader.</summary>
    public MainViewModel() : this(null) { }

    public MainViewModel(string? configPath)
    {
        _configPath = configPath ?? ResolveConfigPath(AppContext.BaseDirectory);
        _groupChangedHandler = (_, _) => ShowStatus(Strings.StatusGroupModified);

        _statusTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _statusTimer.Tick += (_, _) =>
        {
            _statusTimer.Stop();
            StatusVisibility = Visibility.Collapsed;
        };

        AddCommand        = new RelayCommand(_ => AddFolder(),      _ => !IsBusy && ActiveGroup != null);
        RemoveCommand     = new RelayCommand(o => RemoveFolder(o as FolderItem), o => o is FolderItem && !IsBusy && ActiveGroup != null);
        MoveUpCommand     = new RelayCommand(o => Move(o as FolderItem, -1),     o => CanMove(o as FolderItem, -1));
        MoveDownCommand   = new RelayCommand(o => Move(o as FolderItem, +1),     o => CanMove(o as FolderItem, +1));
        SaveCommand       = new RelayCommand(_ => Save(), _ => !IsBusy);
        LaunchCommand     = new RelayCommand(async _ => await LaunchAsync(), _ => ActiveGroup != null && ActiveGroup.Folders.Count > 0 && !IsBusy);
        AddGroupCommand   = new RelayCommand(_ => AddGroup(), _ => !IsBusy);
        RemoveGroupCommand = new RelayCommand(_ => RemoveGroup(), _ => !IsBusy && ActiveGroup != null);
        RenameGroupCommand = new RelayCommand(_ => RenameGroup(), _ => !IsBusy && CanRenameGroup);
        StopCommand       = new RelayCommand(_ => Stop(), _ => IsBusy);

        // Keep Folders proxy in sync with ActiveGroup.Folders changes
        Groups.CollectionChanged += (_, _) => SyncFoldersProxy();
    }

    private void SyncFoldersProxy()
    {
        Folders.Clear();
        if (ActiveGroup != null)
        {
            foreach (var f in ActiveGroup.Folders)
                Folders.Add(f);
        }
        Raise(nameof(EmptyStateVisibility));
    }

    private void RaiseCanExecuteChangedForFolderCommands()
    {
        CommandManager.InvalidateRequerySuggested();
    }

    /// <summary>Subscribe once per group; re-loading must not stack handlers.</summary>
    private void TrackGroup(FolderGroup group)
    {
        group.PropertyChanged += _groupChangedHandler;
        _subscribedGroups.Add(group);
    }

    private void UntrackGroups()
    {
        foreach (var g in _subscribedGroups)
            g.PropertyChanged -= _groupChangedHandler;
        _subscribedGroups.Clear();
    }

    public void Load()
    {
        try
        {
            if (!File.Exists(_configPath))
            {
                // 第一次运行：没有配置文件，直接按当前用户的真实目录生成默认分组，
                // 不再给用户看 YourName 这种不存在的占位路径。
                SeedDefaultGroup();
                ShowStatus(Strings.StatusSeeded);
                return;
            }
            var json = File.ReadAllText(_configPath);

            // 用的是随程序发布的模板？里面的路径可能对不上当前用户（重定向 / 占位符）。
            bool usingTemplate = Path.GetFileName(_configPath)
                .Equals(ExampleFileName, StringComparison.OrdinalIgnoreCase);

            // Detect schema: v3 has "groups", v2 has top-level "folders"
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            UntrackGroups();
            Groups.Clear();

            if (root.TryGetProperty("groups", out _))
            {
                // v3 schema
                var cfg = JsonSerializer.Deserialize<FoldersConfig>(json, JsonReadOpts);
                if (cfg?.Groups != null)
                {
                    foreach (var g in cfg.Groups)
                    {
                        TrackGroup(g);
                        Groups.Add(g);
                    }
                }
                if (!string.IsNullOrEmpty(cfg?.ActiveGroup))
                    ActiveGroup = Groups.FirstOrDefault(g => g.Name == cfg.ActiveGroup);
                ActiveGroup ??= Groups.FirstOrDefault();
            }
            else if (root.TryGetProperty("folders", out _) || root.TryGetProperty("Folders", out _))
            {
                // v2 schema - single anonymous group. FolderItemConverter makes
                // this accept both plain strings and { "path": ... } objects.
                var legacy = JsonSerializer.Deserialize<LegacyFoldersConfig>(json, JsonReadOpts);
                var group = new FolderGroup { Name = Strings.DefaultGroupName };
                foreach (var f in legacy?.Folders ?? new List<FolderItem>())
                {
                    if (!string.IsNullOrWhiteSpace(f.Path))
                        group.Folders.Add(f);
                }
                TrackGroup(group);
                Groups.Add(group);
                ActiveGroup = group;
            }
            else
            {
                ShowStatus(Strings.StatusEmptyInvalid);
                return;
            }

            ExpandPaths();

            if (usingTemplate)
            {
                // 模板里的路径在当前机器上不存在（OneDrive 重定向 / 占位符）：
                // 丢掉它们，全空了就用当前用户的真实目录兜底。
                RemoveMissingPaths();
                if (ActiveGroup is null || ActiveGroup.Folders.Count == 0)
                    SeedDefaultGroup();
            }

            if (ActiveGroup != null)
                Status = Strings.Fmt(Strings.StatusLoaded, Groups.Count, ActiveGroup.Name, ActiveGroup.Folders.Count);
            else
                ShowStatus(Strings.StatusNoActiveGroup);
        }
        catch (Exception ex)
        {
            ShowStatus(Strings.Fmt(Strings.StatusLoadFailed, ex.Message), sticky: true);
        }
    }

    /// <summary>
    /// 首次运行时生成默认分组（桌面 / 文档 / 下载，取当前用户真实存在的目录）。
    /// </summary>
    private void SeedDefaultGroup()
    {
        UntrackGroups();
        Groups.Clear();

        var group = new FolderGroup { Name = Strings.DefaultGroupName };
        foreach (var path in DefaultFolders.Resolve())
            group.Folders.Add(new FolderItem { Path = path });

        TrackGroup(group);
        Groups.Add(group);
        ActiveGroup = group;
    }

    /// <summary>
    /// 把配置里的路径展开（%USERPROFILE% 变量、旧模板的 YourName 占位符）。
    /// 展开后列表里显示、启动时用的都是真实路径。
    /// </summary>
    private void ExpandPaths()
    {
        foreach (var group in Groups)
        {
            foreach (var folder in group.Folders)
            {
                folder.Path = PathExpander.Expand(folder.Path);
            }
        }
    }

    /// <summary>
    /// 丢掉指向不存在目录的路径（只在读模板时用）。
    /// </summary>
    private void RemoveMissingPaths()
    {
        foreach (var group in Groups)
        {
            for (int i = group.Folders.Count - 1; i >= 0; i--)
            {
                var path = group.Folders[i].Path;
                if (string.IsNullOrWhiteSpace(path) || !Directory.Exists(path))
                    group.Folders.RemoveAt(i);
            }
        }
        SyncFoldersProxy();
    }

    /// <summary>v2 (legacy) shape: a flat list of folders.</summary>
    private sealed class LegacyFoldersConfig
    {
        [JsonPropertyName("folders")]
        public List<FolderItem> Folders { get; set; } = new();
    }

    public void Save()
    {
        try
        {
            var cfg = new FoldersConfig
            {
                Groups = Groups.ToList(),
                ActiveGroup = ActiveGroup?.Name ?? ""
            };
            var json = JsonSerializer.Serialize(cfg, JsonWriteOpts);
            WriteConfigAtomic(SaveTargetPath(), json);
            ShowStatus(Strings.Fmt(Strings.StatusSaved, DateTime.Now.ToString("HH:mm:ss")));
        }
        catch (Exception ex)
        {
            ShowStatus(Strings.Fmt(Strings.StatusSaveFailed, ex.Message), sticky: true);
        }
    }

    /// <summary>
    /// Write the config atomically and keep the previous version as .bak.
    /// A half-written config would lose every folder the user configured.
    /// </summary>
    private static void WriteConfigAtomic(string target, string json)
    {
        var dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var tmp = target + ".tmp";
        var bak = target + ".bak";
        File.WriteAllText(tmp, json);

        if (File.Exists(target))
        {
            try
            {
                File.Replace(tmp, target, bak);
                return;
            }
            catch (IOException)
            {
                // File.Replace is not supported everywhere - fall through.
            }
            catch (PlatformNotSupportedException)
            {
                // Same as above.
            }
            File.Copy(target, bak, overwrite: true);
        }

        File.Move(tmp, target, overwrite: true);
    }

    /// <summary>
    /// Never overwrite the shipped sample: when the config currently points at
    /// folders.example.json, save to a sibling folders.json instead.
    /// </summary>
    private string SaveTargetPath()
    {
        if (!Path.GetFileName(_configPath).Equals(ExampleFileName, StringComparison.OrdinalIgnoreCase))
            return _configPath;

        var sibling = Path.Combine(Path.GetDirectoryName(_configPath) ?? AppContext.BaseDirectory, "folders.json");
        return sibling;
    }

    private void AddFolder()
    {
        if (ActiveGroup == null) return;
        var dlg = new OpenFolderDialog { Title = Strings.DlgSelectFolderTitle };
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            var path = dlg.FolderName;
            // 允许重复路径：同一个目录开多个标签是合法用法（早期版本就是这个行为）。
            // 不要在这里加去重检查——用户要的就是「三个一样的标签」。
            // 只是提示一下「这是重复的」，免得以为没添加成功。
            bool duplicate = ActiveGroup.Folders.Any(
                f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase));
            ActiveGroup.Folders.Add(new FolderItem { Path = path });
            SyncFoldersProxy();
            ShowStatus(duplicate
                ? Strings.Fmt(Strings.StatusAddedDuplicate, path)
                : Strings.Fmt(Strings.StatusAdded, path));
        }
    }

    private void RemoveFolder(FolderItem? item)
    {
        if (item == null || ActiveGroup == null) return;
        ActiveGroup.Folders.Remove(item);
        SyncFoldersProxy();
        ShowStatus(Strings.Fmt(Strings.StatusRemoved, item.Path));
    }

    private bool CanMove(FolderItem? item, int delta)
    {
        if (item == null || IsBusy || ActiveGroup == null) return false;
        var idx = ActiveGroup.Folders.IndexOf(item);
        if (idx < 0) return false;
        var newIdx = idx + delta;
        return newIdx >= 0 && newIdx < ActiveGroup.Folders.Count;
    }

    private void Move(FolderItem? item, int delta)
    {
        if (item == null || ActiveGroup == null) return;
        var idx = ActiveGroup.Folders.IndexOf(item);
        ActiveGroup.Folders.Move(idx, idx + delta);
        SyncFoldersProxy();
    }

    /// <summary>
    /// 拖动排序：把某个条目挪到新的位置。
    ///
    /// <paramref name="insertIndex"/> 是「插入点」的下标，**按当前列表算**
    /// （被拖动的条目自己还在列表里）。
    /// 比如把第 0 项拖到第 3 项之后 → insertIndex = 4。
    /// </summary>
    /// <returns>顺序真的变了才返回 true。</returns>
    public bool ReorderFolder(FolderItem? item, int insertIndex)
    {
        if (item == null || ActiveGroup == null) return false;
        var list = ActiveGroup.Folders;
        int from = list.IndexOf(item);
        if (from < 0) return false;

        // 把自己摘掉后，后面的条目下标会前移一位。
        int to = insertIndex;
        if (to > from) to--;
        if (to < 0 || to > list.Count - 1 || to == from) return false;

        list.Move(from, to);
        SyncFoldersProxy();
        SelectedFolder = item;
        ShowStatus(Strings.StatusReordered);
        return true;
    }

    /// <summary>
    /// 双击条目：换成新的文件夹路径（同一个 FolderItem 对象，改的是分组里的那一份）。
    /// </summary>
    /// <returns>路径真的变了才返回 true。</returns>
    public bool ChangeFolderPath(FolderItem? item, string? newPath)
    {
        if (item == null || string.IsNullOrWhiteSpace(newPath)) return false;
        var path = newPath.Trim();
        if (string.Equals(item.Path, path, StringComparison.OrdinalIgnoreCase)) return false;
        item.Path = path;
        ShowStatus(Strings.Fmt(Strings.StatusPathUpdated, path));
        return true;
    }

    private void AddGroup()
    {
        var name = DialogHelper.ShowInput(Strings.DlgNewGroupTitle, Strings.DlgNewGroupMessage);
        if (string.IsNullOrWhiteSpace(name)) return;
        if (Groups.Any(g => g.Name == name))
        {
            ShowStatus(Strings.Fmt(Strings.StatusGroupExists, name));
            return;
        }
        var group = new FolderGroup { Name = name };
        TrackGroup(group);
        Groups.Add(group);
        ActiveGroup = group;
        ShowStatus(Strings.Fmt(Strings.StatusGroupAdded, name));
    }

    private void RemoveGroup()
    {
        if (ActiveGroup == null) return;
        var name = ActiveGroup.Name;
        if (Groups.Count <= 1)
        {
            ShowStatus(Strings.StatusCannotRemoveLast);
            return;
        }
        var result = DialogHelper.ShowConfirm(
            Strings.DlgRemoveGroupTitle,
            Strings.Fmt(Strings.DlgRemoveGroupConfirm, name, ActiveGroup.Folders.Count),
            Strings.DlgDeleteConfirm);
        if (!result) return;
        var idx = Groups.IndexOf(ActiveGroup);
        Groups.Remove(ActiveGroup);
        ActiveGroup = Groups[Math.Max(0, idx - 1)];
        ShowStatus(Strings.Fmt(Strings.StatusGroupRemoved, name));
    }

    private void RenameGroup()
    {
        if (ActiveGroup == null) return;

        // 默认分组是内置的，不允许重命名。
        if (IsDefaultGroup(ActiveGroup))
        {
            ShowStatus(Strings.StatusDefaultGroupNotRenamable);
            return;
        }

        var newName = DialogHelper.ShowInput(
            Strings.DlgRenameGroupTitle,
            Strings.Fmt(Strings.DlgRenameGroupMessage, ActiveGroup.Name),
            ActiveGroup.Name);
        if (string.IsNullOrWhiteSpace(newName) || newName == ActiveGroup.Name) return;
        if (Groups.Any(g => g.Name == newName))
        {
            ShowStatus(Strings.Fmt(Strings.StatusGroupExists, newName));
            return;
        }
        var oldName = ActiveGroup.Name;
        ActiveGroup.Name = newName;
        ShowStatus(Strings.Fmt(Strings.StatusRenamed, oldName, newName));
    }

    private async Task LaunchAsync()
    {
        if (ActiveGroup == null) return;
        IsBusy = true;
        Save();

        _launchCts = new CancellationTokenSource();
        var launcher = new ExplorerLauncher();
        launcher.Log += msg => { ShowStatus(msg); WriteLog(msg); };
        WriteLog($"--- Launch (group: {ActiveGroup.Name}, config: {_configPath}) ---");
        try
        {
            var folderPaths = ActiveGroup.Folders.Select(f => f.Path).ToList();
            var result = await launcher.LaunchAsync(folderPaths, _launchCts.Token);

            if (!result.Succeeded)
            {
                // 失败时**不能**退出：窗口得留着，用户才看得到错在哪。
                ShowStatus(DescribeFailure(result.Failure), sticky: true);
                WriteLog($"[ERROR] launch failed: {result.Failure}");
                return;
            }

            ShowStatus(result.Skipped > 0
                ? Strings.Fmt(Strings.StatusDoneWithSkipped, ActiveGroup.Name, result.Skipped)
                : Strings.Fmt(Strings.StatusDone, ActiveGroup.Name));

            if (AutoExitPolicy.ShouldExit(SettingsService.Current.AutoExitAfterLaunch, result))
            {
                WriteLog("Auto exit enabled -> closing app.");
                await ExitAfterLaunchAsync();
            }
        }
        catch (OperationCanceledException)
        {
            ShowStatus(Strings.StatusStopped);
        }
        catch (Exception ex)
        {
            ShowStatus(Strings.Fmt(Strings.StatusLaunchFailed, ex.Message), sticky: true);
        }
        finally
        {
            _launchCts?.Dispose();
            _launchCts = null;
            IsBusy = false;
        }
    }

    /// <summary>
    /// 启动成功后等一小会儿再退出。
    ///
    /// 延迟的意义：让用户看到「已完成」的状态提示，
    /// 也给 explorer 一点缓冲（最后一个 Tab 的回车刚发出去）。
    /// </summary>
    private async Task ExitAfterLaunchAsync()
    {
        ShowStatus(Strings.StatusExitingSoon);
        await Task.Delay(AutoExitDelayMs).ConfigureAwait(true);
        AutoExitRequested?.Invoke();
    }

    /// <summary>把启动失败的原因翻译成人话。</summary>
    private static string DescribeFailure(LaunchFailure failure) => failure switch
    {
        LaunchFailure.NoFolders => Strings.StatusLaunchNoFolders,
        LaunchFailure.NoValidFolders => Strings.StatusLaunchNoValidFolders,
        LaunchFailure.WindowNotFound => Strings.StatusLaunchNoWindow,
        _ => Strings.Fmt(Strings.StatusLaunchFailed, failure.ToString()),
    };

    /// <summary>
    /// 启动即自动执行一次（设置里的「启动时自动打开上次分组」）。
    /// </summary>
    public void AutoLaunchActiveGroup()
    {
        if (ActiveGroup is null || ActiveGroup.Folders.Count == 0) return;
        _ = LaunchAsync();
    }

    private void Stop()
    {
        try
        {
            _launchCts?.Cancel();
            ShowStatus(Strings.StatusStopping);
        }
        catch (ObjectDisposedException)
        {
            // Nothing to cancel.
        }
    }

    /// <summary>Append a line to the log file. Never throws.</summary>
    private void WriteLog(string message)
    {
        try
        {
            var dir = Path.GetDirectoryName(LogFilePath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            File.AppendAllText(LogFilePath, $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {message}{Environment.NewLine}");
        }
        catch
        {
            // Logging must never break the app.
        }
    }
}
