using System.Text.Json.Serialization;
using QuickLauncher.Wpf.ViewModels;

namespace QuickLauncher.Wpf.Models;

public sealed class FolderItem : ObservableObject
{
    private string _path = "";
    [JsonPropertyName("path")]
    public string Path
    {
        get => _path;
        set => SetField(ref _path, value);
    }
}
