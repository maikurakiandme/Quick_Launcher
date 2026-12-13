using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using QuickLauncher.Wpf.Models;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// Reads a folder entry in either shape:
///   "C:\\path"            (plain string - what hand-written v2 files use)
///   { "path": "C:\\path" } (object - what the WPF app writes)
/// and always writes the object form.
///
/// The v3 schema uses objects, but string entries are extremely common in
/// hand-edited files (and were even documented that way before), so reading
/// has to tolerate both. Writing stays canonical so the file round-trips.
/// </summary>
public sealed class FolderItemConverter : JsonConverter<FolderItem>
{
    public override FolderItem? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return new FolderItem { Path = reader.GetString() ?? "" };

            case JsonTokenType.Null:
                return null;

            case JsonTokenType.StartObject:
            {
                var item = new FolderItem();
                while (reader.Read())
                {
                    if (reader.TokenType == JsonTokenType.EndObject) return item;
                    if (reader.TokenType != JsonTokenType.PropertyName) continue;

                    var property = reader.GetString() ?? "";
                    if (!reader.Read()) break;

                    if (string.Equals(property, "path", StringComparison.OrdinalIgnoreCase))
                    {
                        if (reader.TokenType == JsonTokenType.String)
                            item.Path = reader.GetString() ?? "";
                        else if (reader.TokenType == JsonTokenType.Number || reader.TokenType == JsonTokenType.True || reader.TokenType == JsonTokenType.False)
                            item.Path = reader.GetDouble().ToString(System.Globalization.CultureInfo.InvariantCulture);
                    }
                }
                return item;
            }

            default:
                reader.Skip();
                return null;
        }
    }

    public override void Write(Utf8JsonWriter writer, FolderItem value, JsonSerializerOptions options)
    {
        writer.WriteStartObject();
        writer.WriteString("path", value.Path);
        writer.WriteEndObject();
    }
}
