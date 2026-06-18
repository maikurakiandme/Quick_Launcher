using System.Collections.Generic;
using System.Text.Json.Serialization;

namespace QuickLauncher.Wpf.Models;

public sealed class FoldersConfig
{
    [JsonPropertyName("groups")]
    public List<FolderGroup> Groups { get; set; } = new();

    [JsonPropertyName("activeGroup")]
    public string ActiveGroup { get; set; } = "";
}
