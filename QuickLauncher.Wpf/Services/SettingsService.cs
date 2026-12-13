using System.IO;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using QuickLauncher.Wpf.Models;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// 读写 settings.json。
///
/// 与 folders.json 一样采用「临时文件 + 替换」的原子写入，
/// 避免写到一半断电把设置弄坏。
/// </summary>
public static class SettingsService
{
    private static readonly JsonSerializerOptions ReadOpts = new()
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter() },
    };

    private static readonly JsonSerializerOptions WriteOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    private static AppSettings? _cached;

    /// <summary>当前设置（首次访问时从磁盘加载）。</summary>
    public static AppSettings Current => _cached ??= Load(ResolveSettingsPath());

    /// <summary>设置文件路径：与配置文件同目录。</summary>
    public static string ResolveSettingsPath() =>
        ConfigLocator.ResolveSettingsPath(ConfigLocator.ResolveConfigPath(AppContext.BaseDirectory));

    /// <summary>从磁盘读取设置；文件不存在或损坏时返回默认设置。</summary>
    public static AppSettings Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return new AppSettings();
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<AppSettings>(json, ReadOpts) ?? new AppSettings();
        }
        catch
        {
            // 设置损坏不能让应用起不来，回退到默认值。
            return new AppSettings();
        }
    }

    /// <summary>原子写入设置。</summary>
    public static void Save(AppSettings settings, string? path = null)
    {
        var target = path ?? ResolveSettingsPath();
        var dir = Path.GetDirectoryName(target);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(settings, WriteOpts);
        var tmp = target + ".tmp";
        File.WriteAllText(tmp, json);

        if (File.Exists(target))
        {
            try
            {
                File.Replace(tmp, target, target + ".bak");
                return;
            }
            catch (IOException)
            {
                // File.Replace 在某些文件系统上不可用，退回覆盖写。
            }
            catch (PlatformNotSupportedException)
            {
                // 同上。
            }
        }

        File.Move(tmp, target, overwrite: true);
    }

    /// <summary>保存并刷新缓存。</summary>
    public static void SaveCurrent()
    {
        Save(Current);
        _cached = Current;
    }
}
