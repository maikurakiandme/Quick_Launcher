using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuickLauncher.Wpf.Services;

/// <summary>app payload 里的一个文件。</summary>
public sealed class AppManifestFile
{
    [JsonPropertyName("name")]
    public string Name { get; set; } = "";

    [JsonPropertyName("sha256")]
    public string Sha256 { get; set; } = "";

    [JsonPropertyName("size")]
    public long Size { get; set; }
}

/// <summary>
/// app 清单：描述「应用自己那几个文件」的版本与哈希。
///
/// 为什么需要它：增量更新只能替换**独立成文件**的应用代码。
/// 自包含发布把 app dll 塞进了 70MB 的单文件包，就没法只换 200KB 的代码，
/// 所以安装版改成「apphost + app dll + 运行时文件」的目录布局，
/// 清单只管 app 自己那几个文件（.NET 运行时不在清单里）。
///
/// 清单由发布流程生成（CI 里跑 `QuickLauncher.exe --export-manifest <目录>`），
/// 格式的生成与解析都在这里，保证两边不会漂移。
/// </summary>
public sealed class AppManifest
{
    /// <summary>清单文件名。</summary>
    public const string FileName = "app-manifest.json";

    /// <summary>序列化选项（camelCase + 缩进，方便人看）。</summary>
    public static readonly JsonSerializerOptions JsonOpts = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    /// <summary>app 版本，例如 1.2.0。</summary>
    [JsonPropertyName("version")]
    public string Version { get; set; } = "";

    /// <summary>运行时标识（coreclr.dll 的文件版本）；空 = 框架依赖 / 无法判定。</summary>
    [JsonPropertyName("runtimeVersion")]
    public string RuntimeVersion { get; set; } = "";

    /// <summary>app payload 里的文件。</summary>
    [JsonPropertyName("files")]
    public List<AppManifestFile> Files { get; set; } = new();

    /// <summary>程序基名（QuickLauncher）。</summary>
    public static string AppBaseName =>
        Assembly.GetExecutingAssembly().GetName().Name ?? "QuickLauncher";

    /// <summary>
    /// 这个文件是不是「app 自己的文件」（也就是增量更新能替换的那些）。
    ///
    /// 规则：名字以程序名开头（exe / dll / deps.json / runtimeconfig.json）
    /// 或属于固定几个附加文件。.NET 运行时的 dll 一律不算。
    /// </summary>
    public static bool IsPayloadFile(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName)) return false;
        if (fileName.Equals(FileName, StringComparison.OrdinalIgnoreCase)) return false;

        if (fileName.StartsWith(AppBaseName, StringComparison.OrdinalIgnoreCase)) return true;

        return fileName.Equals("app.ico", StringComparison.OrdinalIgnoreCase)
            || fileName.Equals("folders.example.json", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>扫描目录，生成清单（只收 payload 文件）。</summary>
    public static AppManifest Build(string appDir, string version)
    {
        var manifest = new AppManifest
        {
            Version = version,
            RuntimeVersion = DetectRuntimeVersion(appDir),
        };

        if (!Directory.Exists(appDir)) return manifest;

        foreach (var path in Directory.EnumerateFiles(appDir, "*", SearchOption.TopDirectoryOnly))
        {
            var name = Path.GetFileName(path);
            if (!IsPayloadFile(name)) continue;

            manifest.Files.Add(new AppManifestFile
            {
                Name = name,
                Sha256 = UpdateService.ComputeSha256(path),
                Size = new FileInfo(path).Length,
            });
        }

        manifest.Files.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
        return manifest;
    }

    /// <summary>读清单；文件不存在或坏了返回 null。</summary>
    public static AppManifest? Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return null;
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<AppManifest>(json, JsonOpts);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>写清单（原子写）。</summary>
    public void Save(string path)
    {
        var dir = Path.GetDirectoryName(path);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(this, JsonOpts);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, path, overwrite: true);
    }

    /// <summary>
    /// 运行时标识：coreclr.dll 的文件版本 + 内容哈希。
    ///
    /// <para>客户端和发布流程用同一个算法算这个值：值不一致说明 .NET 运行时换了，
    /// 增量更新覆盖不了运行时，得走整包安装。
    /// （哈希是为了避开“版本号一样但文件不同”的情况）</para>
    ///
    /// <para><b>框架依赖发布下这里返回空字符串</b>（安装目录里没有 coreclr.dll）：
    /// 运行时不再随应用分发，机器上装的是共享运行时，
    /// 应用升级根本碰不到它，所以不需要“运行时是否变了”这个判断。</para>
    /// </summary>
    public static string DetectRuntimeVersion(string appDir)
    {
        try
        {
            var coreclr = Path.Combine(appDir, "coreclr.dll");
            if (!File.Exists(coreclr)) return "";

            var info = System.Diagnostics.FileVersionInfo.GetVersionInfo(coreclr);
            var version = info.FileVersion ?? "";
            var hash = UpdateService.ComputeSha256(coreclr);
            return $"{version}|{hash[..Math.Min(16, hash.Length)]}";
        }
        catch
        {
            return "";
        }
    }

    /// <summary>按文件名找清单里的文件。</summary>
    public AppManifestFile? Find(string fileName)
        => Files.FirstOrDefault(f => string.Equals(f.Name, fileName, StringComparison.OrdinalIgnoreCase));
}
