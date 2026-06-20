using System.Collections.ObjectModel;
using System.Text.Json.Serialization;
using QuickLauncher.Wpf.ViewModels;

namespace QuickLauncher.Wpf.Models;

public sealed class FolderGroup : ObservableObject
{
    private string _name = "";
    [JsonPropertyName("name")]
    public string Name
    {
        get => _name;
        set => SetField(ref _name, value);
    }

    [JsonPropertyName("folders")]
    public ObservableCollection<FolderItem> Folders { get; set; } = new();
}
