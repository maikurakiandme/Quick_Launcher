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
using Microsoft.Win32;
using QuickLauncher.Wpf.Models;
using QuickLauncher.Wpf.Services;

namespace QuickLauncher.Wpf.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    // Resolve folders.json at startup. Prefer the exe's own directory, then
    // walk upward so F5 / Debug / Release / publish all share ONE file. The
    // resolved path is cached and used for both Load and Save, so writes
    // always land in the same place reads came from.
    private readonly string _configPath;

    /// <summary>Shipped sample config - never written to (see <see cref="SaveTargetPath"/>).</summary>
    private const string ExampleFileName = "folders.example.json";

    /// <summary>
    /// Decide which config file to use.
    /// Order: the exe's own folder, then upward for the user's config, then
    /// upward for the shipped sample (fresh clone has no folders.json).
    /// </summary>
    public static string ResolveConfigPath(string baseDirectory)
    {
        var local = Path.Combine(baseDirectory, "folders.json");
        if (File.Exists(local)) return local;

        return FindUpward(baseDirectory, "folders.json")
            ?? FindUpward(baseDirectory, ExampleFileName)
            ?? local;
    }

    private static string? FindUpward(string baseDirectory, string fileName)
    {
        var dir = new DirectoryInfo(baseDirectory);
        while (dir != null)
        {
            var candidate = Path.Combine(dir.FullName, fileName);
            if (File.Exists(candidate)) return candidate;
            dir = dir.Parent;
        }
        return null;
    }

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

    /// <summary>Absolute path of the config file in use - shown in the UI.</summary>
    public string ConfigPathText { get; }

    /// <summary>Application version - shown in the UI.</summary>
    public string VersionText { get; }

    private FolderGroup? _activeGroup;
    public FolderGroup? ActiveGroup
    {
        get => _activeGroup;
        set
        {
            if (SetField(ref _activeGroup, value))
            {
                SyncFoldersProxy();
                RaiseCanExecuteChangedForFolderCommands();
            }
        }
    }

    private string _status = "Ready.";
    public string Status
    {
        get => _status;
        set => SetField(ref _status, value);
    }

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

    /// <summary>Log file next to the config - helps when users report problems.</summary>
    private string LogFilePath => Path.Combine(
        Path.GetDirectoryName(_configPath) ?? AppContext.BaseDirectory, "quicklauncher.log");

    /// <summary>Parameterless constructor - required by the XAML loader.</summary>
    public MainViewModel() : this(null) { }

    public MainViewModel(string? configPath)
    {
        _configPath = configPath ?? ResolveConfigPath(AppContext.BaseDirectory);
        _groupChangedHandler = (_, _) => Status = "Group modified (remember to Save).";

        ConfigPathText = $"Config: {_configPath}";
        VersionText = "v" + (Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString()
            ?? "?");

        AddCommand        = new RelayCommand(_ => AddFolder(),      _ => !IsBusy && ActiveGroup != null);
        RemoveCommand     = new RelayCommand(o => RemoveFolder(o as FolderItem), o => o is FolderItem && !IsBusy && ActiveGroup != null);
        MoveUpCommand     = new RelayCommand(o => Move(o as FolderItem, -1),     o => CanMove(o as FolderItem, -1));
        MoveDownCommand   = new RelayCommand(o => Move(o as FolderItem, +1),     o => CanMove(o as FolderItem, +1));
        SaveCommand       = new RelayCommand(_ => Save(), _ => !IsBusy);
        LaunchCommand     = new RelayCommand(async _ => await LaunchAsync(), _ => ActiveGroup != null && ActiveGroup.Folders.Count > 0 && !IsBusy);
        AddGroupCommand   = new RelayCommand(_ => AddGroup(), _ => !IsBusy);
        RemoveGroupCommand = new RelayCommand(_ => RemoveGroup(), _ => !IsBusy && ActiveGroup != null);
        RenameGroupCommand = new RelayCommand(_ => RenameGroup(), _ => !IsBusy && ActiveGroup != null);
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
                Status = "No folders.json - click Add to start.";
                return;
            }
            var json = File.ReadAllText(_configPath);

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
                var group = new FolderGroup { Name = "默认" };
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
                Status = "Empty or invalid folders.json.";
                return;
            }

            if (ActiveGroup != null)
                Status = $"Loaded {Groups.Count} group(s), active: {ActiveGroup.Name} ({ActiveGroup.Folders.Count} folders).";
            else
                Status = "No active group.";
        }
        catch (Exception ex)
        {
            Status = $"Load failed: {ex.Message}";
        }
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
            Status = $"Saved at {DateTime.Now:HH:mm:ss}.";
        }
        catch (Exception ex)
        {
            Status = $"Save failed: {ex.Message}";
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
        var dlg = new OpenFolderDialog { Title = "Select folder" };
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            var path = dlg.FolderName;
            if (ActiveGroup.Folders.Any(f => string.Equals(f.Path, path, StringComparison.OrdinalIgnoreCase)))
            {
                Status = "Already in this group.";
                return;
            }
            ActiveGroup.Folders.Add(new FolderItem { Path = path });
            SyncFoldersProxy();
            Status = $"Added: {path}";
        }
    }

    private void RemoveFolder(FolderItem? item)
    {
        if (item == null || ActiveGroup == null) return;
        ActiveGroup.Folders.Remove(item);
        SyncFoldersProxy();
        Status = $"Removed: {item.Path}";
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

    private void AddGroup()
    {
        var name = PromptForInput("New group name:", "Add Group");
        if (string.IsNullOrWhiteSpace(name)) return;
        if (Groups.Any(g => g.Name == name))
        {
            Status = $"Group '{name}' already exists.";
            return;
        }
        var group = new FolderGroup { Name = name };
        TrackGroup(group);
        Groups.Add(group);
        ActiveGroup = group;
        Status = $"Added group: {name}";
    }

    private void RemoveGroup()
    {
        if (ActiveGroup == null) return;
        var name = ActiveGroup.Name;
        if (Groups.Count <= 1)
        {
            Status = "Cannot remove the last group.";
            return;
        }
        var result = System.Windows.MessageBox.Show(
            $"Delete group '{name}' and its {ActiveGroup.Folders.Count} folder(s)?",
            "Remove Group",
            MessageBoxButton.OKCancel,
            MessageBoxImage.Warning);
        if (result != MessageBoxResult.OK) return;
        var idx = Groups.IndexOf(ActiveGroup);
        Groups.Remove(ActiveGroup);
        ActiveGroup = Groups[Math.Max(0, idx - 1)];
        Status = $"Removed group: {name}";
    }

    private void RenameGroup()
    {
        if (ActiveGroup == null) return;
        var newName = PromptForInput($"Rename '{ActiveGroup.Name}' to:", "Rename Group", ActiveGroup.Name);
        if (string.IsNullOrWhiteSpace(newName) || newName == ActiveGroup.Name) return;
        if (Groups.Any(g => g.Name == newName))
        {
            Status = $"Group '{newName}' already exists.";
            return;
        }
        var oldName = ActiveGroup.Name;
        ActiveGroup.Name = newName;
        Status = $"Renamed: {oldName} -> {newName}";
    }

    private string? PromptForInput(string message, string title, string defaultValue = "")
    {
        // Simple input dialog using Microsoft.VisualBasic.Interaction.InputBox
        return Microsoft.VisualBasic.Interaction.InputBox(message, title, defaultValue);
    }

    private async Task LaunchAsync()
    {
        if (ActiveGroup == null) return;
        IsBusy = true;
        Save();

        _launchCts = new CancellationTokenSource();
        var launcher = new ExplorerLauncher();
        launcher.Log += msg => { Status = msg; WriteLog(msg); };
        WriteLog($"--- Launch (group: {ActiveGroup.Name}, config: {_configPath}) ---");
        try
        {
            var folderPaths = ActiveGroup.Folders.Select(f => f.Path).ToList();
            await launcher.LaunchAsync(folderPaths, _launchCts.Token);
            Status = $"Done. (group: {ActiveGroup.Name})";
        }
        catch (OperationCanceledException)
        {
            Status = "Stopped.";
        }
        catch (Exception ex)
        {
            Status = $"Launch failed: {ex.Message}";
        }
        finally
        {
            _launchCts?.Dispose();
            _launchCts = null;
            IsBusy = false;
        }
    }

    private void Stop()
    {
        try
        {
            _launchCts?.Cancel();
            Status = "Stopping...";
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
