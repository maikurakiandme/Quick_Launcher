using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.Win32;
using QuickLauncher.Wpf.Models;
using QuickLauncher.Wpf.Services;

namespace QuickLauncher.Wpf.ViewModels;

public sealed class MainViewModel : ObservableObject
{
    private static readonly string ConfigPath =
        Path.Combine(AppContext.BaseDirectory, "folders.json");

    private static readonly JsonSerializerOptions JsonReadOpts = new()
    {
        PropertyNameCaseInsensitive = true,
    };

    private static readonly JsonSerializerOptions JsonWriteOpts = new()
    {
        WriteIndented = true,
    };

    public ObservableCollection<FolderItem> Folders { get; } = new();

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
        set => SetField(ref _isBusy, value);
    }

    public RelayCommand AddCommand { get; }
    public RelayCommand RemoveCommand { get; }
    public RelayCommand MoveUpCommand { get; }
    public RelayCommand MoveDownCommand { get; }
    public RelayCommand SaveCommand { get; }
    public RelayCommand LaunchCommand { get; }

    public MainViewModel()
    {
        AddCommand      = new RelayCommand(_ => AddFolder(),      _ => !IsBusy);
        RemoveCommand   = new RelayCommand(o => RemoveFolder(o as FolderItem), o => o is FolderItem && !IsBusy);
        MoveUpCommand   = new RelayCommand(o => Move(o as FolderItem, -1),     o => CanMove(o as FolderItem, -1));
        MoveDownCommand = new RelayCommand(o => Move(o as FolderItem, +1),     o => CanMove(o as FolderItem, +1));
        SaveCommand     = new RelayCommand(_ => Save(), _ => !IsBusy);
        LaunchCommand   = new RelayCommand(async _ => await LaunchAsync(), _ => Folders.Count > 0 && !IsBusy);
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
            var cfg = JsonSerializer.Deserialize<FoldersConfig>(json, JsonReadOpts);
            Folders.Clear();
            if (cfg?.Folders != null)
            {
                foreach (var p in cfg.Folders)
                    Folders.Add(new FolderItem { Path = p });
            }
            Status = $"Loaded {Folders.Count} folder(s).";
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
                Folders = Folders.Select(f => f.Path).ToList()
            };
            var json = JsonSerializer.Serialize(cfg, JsonWriteOpts);
            File.WriteAllText(ConfigPath, json);
            Status = $"Saved at {DateTime.Now:HH:mm:ss}.";
        }
        catch (Exception ex)
        {
            Status = $"Save failed: {ex.Message}";
        }
    }

    private void AddFolder()
    {
        var dlg = new OpenFolderDialog { Title = "Select folder" };
        if (dlg.ShowDialog() == true && !string.IsNullOrWhiteSpace(dlg.FolderName))
        {
            Folders.Add(new FolderItem { Path = dlg.FolderName });
            Status = $"Added: {dlg.FolderName}";
        }
    }

    private void RemoveFolder(FolderItem? item)
    {
        if (item == null) return;
        Folders.Remove(item);
        Status = $"Removed: {item.Path}";
    }

    private bool CanMove(FolderItem? item, int delta)
    {
        if (item == null || IsBusy) return false;
        var idx = Folders.IndexOf(item);
        if (idx < 0) return false;
        var newIdx = idx + delta;
        return newIdx >= 0 && newIdx < Folders.Count;
    }

    private void Move(FolderItem? item, int delta)
    {
        if (item == null) return;
        var idx = Folders.IndexOf(item);
        Folders.Move(idx, idx + delta);
    }

    private async Task LaunchAsync()
    {
        IsBusy = true;
        Save();
        var launcher = new ExplorerLauncher();
        launcher.Log += msg => Status = msg;
        try
        {
            await launcher.LaunchAsync(Folders.Select(f => f.Path).ToList());
            Status = "Done.";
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
