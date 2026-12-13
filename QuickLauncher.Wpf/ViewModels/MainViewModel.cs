using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Microsoft.Win32;
using QuickLauncher.Wpf.Models;
using QuickLauncher.Wpf.Services;

namespace QuickLauncher.Wpf.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    // Resolve folders.json at startup. Prefer the project root (walk upward from the
    // exe directory) so F5 / Debug / Release / publish all share ONE file. Fallback
    // to the exe's own directory (the published-bundle case where there is no
    // project root to walk up to). The resolved path is cached and used for both
    // Load and Save, so writes always land in the same place reads came from.
    private static readonly string ConfigPath = ResolveConfigPath();

    private static string ResolveConfigPath()
    {
        var local = Path.Combine(AppContext.BaseDirectory, "folders.json");
        if (File.Exists(local)) return local;

        // Walk up from the exe folder looking for the user's own config first,
        // then for the shipped sample (fresh clone has no folders.json).
        return FindUpward("folders.json")
            ?? FindUpward(ExampleFileName)
            ?? local;
    }

    /// <summary>Shipped sample config — never written to (see <see cref="Save"/>).</summary>
    private const string ExampleFileName = "folders.example.json";

    private static string? FindUpward(string fileName)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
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
        // works only when FolderGroup.Folders has a public setter — see the
        // models' notes. init-only getters return 0 items under case-insensitive
        // read (dotnet/runtime quirk; verified on net8.0).
        PropertyNameCaseInsensitive = true,
    };

    private static readonly JsonSerializerOptions JsonWriteOpts = new()
    {
        WriteIndented = true,
        // Defense in depth: even if a future Model forgets [JsonPropertyName],
        // the written file uses v3's lowercase field names instead of the
        // default PascalCase. Matches the schema documented in CLAUDE.md.
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    // All groups (ComboBox binds here)
    public ObservableCollection<FolderGroup> Groups { get; } = new();

    // DataGrid binds to this - proxy that points to ActiveGroup.Folders
    public ObservableCollection<FolderItem> Folders { get; } = new();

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

    public MainViewModel()
    {
        AddCommand        = new RelayCommand(_ => AddFolder(),      _ => !IsBusy && ActiveGroup != null);
        RemoveCommand     = new RelayCommand(o => RemoveFolder(o as FolderItem), o => o is FolderItem && !IsBusy && ActiveGroup != null);
        MoveUpCommand     = new RelayCommand(o => Move(o as FolderItem, -1),     o => CanMove(o as FolderItem, -1));
        MoveDownCommand   = new RelayCommand(o => Move(o as FolderItem, +1),     o => CanMove(o as FolderItem, +1));
        SaveCommand       = new RelayCommand(_ => Save(), _ => !IsBusy);
        LaunchCommand     = new RelayCommand(async _ => await LaunchAsync(), _ => ActiveGroup != null && ActiveGroup.Folders.Count > 0 && !IsBusy);
        AddGroupCommand   = new RelayCommand(_ => AddGroup(), _ => !IsBusy);
        RemoveGroupCommand = new RelayCommand(_ => RemoveGroup(), _ => !IsBusy && ActiveGroup != null);
        RenameGroupCommand = new RelayCommand(_ => RenameGroup(), _ => !IsBusy && ActiveGroup != null);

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

    public void Load()
    {
        try
        {
            if (!File.Exists(ConfigPath))
            {
                Status = "No folders.json - click Add to start.";
                return;
            }
            var json = File.ReadAllText(ConfigPath);

            // Detect schema: v3 has "groups", v2 has top-level "folders"
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            Groups.Clear();

            if (root.TryGetProperty("groups", out _))
            {
                // v3 schema
                var cfg = JsonSerializer.Deserialize<FoldersConfig>(json, JsonReadOpts);
                if (cfg?.Groups != null)
                {
                    foreach (var g in cfg.Groups)
                    {
                        g.PropertyChanged += (_, _) => Status = "Group modified (remember to Save).";
                        Groups.Add(g);
                    }
                }
                if (!string.IsNullOrEmpty(cfg?.ActiveGroup))
                    ActiveGroup = Groups.FirstOrDefault(g => g.Name == cfg.ActiveGroup);
                ActiveGroup ??= Groups.FirstOrDefault();
            }
            else if (root.TryGetProperty("folders", out _) || root.TryGetProperty("Folders", out _))
            {
                // v2 schema fallback - read directly via JsonElement (avoids nested-class deserialization quirks)
                // Check both lowercase "folders" (correct) and "Folders" (legacy bad writes from WPF v3.0 before JsonPropertyName fix)
                var foldersProp = root.TryGetProperty("folders", out var foldersEl) ? foldersEl : root.GetProperty("Folders");
                var group = new FolderGroup { Name = "默认" };
                if (foldersProp.ValueKind == JsonValueKind.Array)
                {
                    foreach (var f in foldersProp.EnumerateArray())
                    {
                        if (f.ValueKind == JsonValueKind.String)
                        {
                            var path = f.GetString();
                            if (!string.IsNullOrWhiteSpace(path))
                                group.Folders.Add(new FolderItem { Path = path });
                        }
                    }
                }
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
            File.WriteAllText(SaveTargetPath(), json);
            Status = $"Saved at {DateTime.Now:HH:mm:ss}.";
        }
        catch (Exception ex)
        {
            Status = $"Save failed: {ex.Message}";
        }
    }

    /// <summary>
    /// Never overwrite the shipped sample: when the config currently points at
    /// folders.example.json, save to a sibling folders.json instead.
    /// </summary>
    private static string SaveTargetPath()
    {
        if (!Path.GetFileName(ConfigPath).Equals(ExampleFileName, StringComparison.OrdinalIgnoreCase))
            return ConfigPath;

        var sibling = Path.Combine(Path.GetDirectoryName(ConfigPath) ?? AppContext.BaseDirectory, "folders.json");
        return sibling;
    }

    private void AddFolder()
    {
        if (ActiveGroup == null) return;
        var dlg = new OpenFolderDialog { Title = "Select folder" };
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            ActiveGroup.Folders.Add(new FolderItem { Path = dlg.FolderName });
            SyncFoldersProxy();
            Status = $"Added: {dlg.FolderName}";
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
        group.PropertyChanged += (_, _) => Status = "Group modified (remember to Save).";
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
        var launcher = new ExplorerLauncher();
        launcher.Log += msg => Status = msg;
        try
        {
            var folderPaths = ActiveGroup.Folders.Select(f => f.Path).ToList();
            await launcher.LaunchAsync(folderPaths);
            Status = $"Done. (group: {ActiveGroup.Name})";
        }
        catch (Exception ex)
        {
            Status = $"Launch failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}
