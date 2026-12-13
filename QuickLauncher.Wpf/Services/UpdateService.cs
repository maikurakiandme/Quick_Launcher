using System;
using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace QuickLauncher.Wpf.Services;

/// <summary>GitHub Release 上的一个附件。</summary>
/// <param name="Name">附件名，例如 QuickLauncher-Setup-1.1.0.msi。</param>
/// <param name="DownloadUrl">下载地址。</param>
/// <param name="Size">字节数。</param>
/// <param name="Sha256">GitHub 提供的 sha256 摘要（形如 "sha256:ab12…"），可能为空。</param>
public sealed record ReleaseAsset(string Name, string DownloadUrl, long Size, string? Sha256);

/// <summary>一次发布的信息。</summary>
/// <param name="TagName">标签名，例如 v1.1.0。</param>
/// <param name="Version">解析出的版本号。</param>
/// <param name="HtmlUrl">发布页地址。</param>
/// <param name="IsPrerelease">是否预发布。</param>
/// <param name="Assets">附件列表。</param>
public sealed record ReleaseInfo(
    string TagName,
    Version Version,
    string HtmlUrl,
    bool IsPrerelease,
    IReadOnlyList<ReleaseAsset> Assets);

/// <summary>下载进度。</summary>
/// <param name="BytesReceived">已下载字节。</param>
/// <param name="TotalBytes">总字节，未知时为 -1。</param>
/// <param name="Percent">百分比 0-100，未知时为 -1。</param>
public readonly record struct DownloadProgress(long BytesReceived, long TotalBytes, int Percent);

/// <summary>
/// 应用内更新：查 GitHub Releases → 下载安装包 → 校验 SHA256 → 交给 msiexec 静默升级。
///
/// 只依赖 .NET 自带的 HttpClient，不引入任何第三方更新库。
/// </summary>
public sealed class UpdateService
{
    private const string RepoApiBase = "https://api.github.com/repos/maikurakiandme/Quick_Launcher/releases/latest";

    /// <summary>
    /// 允许用环境变量把「更新源」指到本地（离线测试用）。
    ///
    /// <b>只接受回环地址</b>（127.0.0.1 / localhost）：否则一个恶意环境变量
    /// 就能把更新指向别人的服务器，让应用下载并执行任意代码。
    /// </summary>
    public const string UpdateApiOverrideEnv = "QUICKLAUNCHER_UPDATE_API";

    /// <summary>当前生效的「最新版本」接口地址。</summary>
    public static string ApiBase
    {
        get
        {
            var overrideUrl = Environment.GetEnvironmentVariable(UpdateApiOverrideEnv);
            if (!string.IsNullOrWhiteSpace(overrideUrl) && IsLoopback(overrideUrl))
                return overrideUrl.TrimEnd('/') + "/releases/latest";
            return RepoApiBase;
        }
    }

    /// <summary>是不是本机回环地址。</summary>
    private static bool IsLoopback(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return false;
        if (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps) return false;
        return uri.IsLoopback;
    }

    private readonly HttpClient _http;

    public UpdateService(HttpClient? http = null)
    {
        _http = http ?? new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        if (!_http.DefaultRequestHeaders.UserAgent.Any())
            _http.DefaultRequestHeaders.UserAgent.Add(new System.Net.Http.Headers.ProductInfoHeaderValue("QuickLauncher", "1.0"));
    }

    /// <summary>查询最新发布版本。</summary>
    public async Task<ReleaseInfo> GetLatestAsync(CancellationToken ct = default)
    {
        using var response = await _http.GetAsync(ApiBase, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        return ParseRelease(json);
    }

    /// <summary>解析 Releases API 返回的 JSON。</summary>
    public static ReleaseInfo ParseRelease(string json)
    {
        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;

        var tag = root.TryGetProperty("tag_name", out var tagEl) ? tagEl.GetString() ?? "" : "";
        var html = root.TryGetProperty("html_url", out var htmlEl) ? htmlEl.GetString() ?? "" : "";
        var pre = root.TryGetProperty("prerelease", out var preEl) && preEl.ValueKind == JsonValueKind.True;

        var assets = new List<ReleaseAsset>();
        if (root.TryGetProperty("assets", out var assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
        {
            foreach (var a in assetsEl.EnumerateArray())
            {
                var name = a.TryGetProperty("name", out var n) ? n.GetString() ?? "" : "";
                if (name.Length == 0) continue;
                var url = a.TryGetProperty("browser_download_url", out var u) ? u.GetString() ?? "" : "";
                var size = a.TryGetProperty("size", out var s) && s.TryGetInt64(out var sv) ? sv : 0L;
                string? digest = null;
                if (a.TryGetProperty("digest", out var d) && d.ValueKind == JsonValueKind.String)
                {
                    var raw = d.GetString();
                    if (!string.IsNullOrWhiteSpace(raw))
                        digest = raw.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase) ? raw[7..] : raw;
                }
                assets.Add(new ReleaseAsset(name, url, size, digest));
            }
        }

        var version = ParseVersion(tag) ?? new Version(0, 0, 0);
        return new ReleaseInfo(tag, version, html, pre, assets);
    }

    /// <summary>把 "v1.2.3" / "1.2.3" 解析成 Version（总是三段，缺失的补 0）。</summary>
    public static Version? ParseVersion(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag)) return null;
        var s = tag.Trim();
        if (s.StartsWith("v", StringComparison.OrdinalIgnoreCase)) s = s[1..];
        // 去掉可能的预发布后缀，例如 "1.2.3-beta.1"
        var dash = s.IndexOf('-');
        if (dash > 0) s = s[..dash];
        if (!System.Version.TryParse(s, out var v)) return null;

        // 统一成三段版本，避免 "2.0"（Build = -1）和 "2.0.0" 比较时出错。
        return new Version(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));
    }

    /// <summary>判断目标版本是否比当前版本新。</summary>
    public static bool IsNewer(Version current, Version candidate)
    {
        var a = Normalize(current);
        var b = Normalize(candidate);
        return b > a;
    }

    private static Version Normalize(Version v) =>
        new(v.Major, Math.Max(0, v.Minor), Math.Max(0, v.Build));

    /// <summary>在附件列表里找安装包（优先 .msi）。</summary>
    public static ReleaseAsset? FindInstaller(ReleaseInfo release)
    {
        return release.Assets.FirstOrDefault(a => a.Name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase))
            ?? release.Assets.FirstOrDefault(a => a.Name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 下载附件到指定文件，支持断点续传（已存在的部分文件会被续传，而不是重下）。
    ///
    /// 边界：本地 .part 刚好等于文件全长时，服务器会返回 416
    /// （Requested Range Not Satisfiable）——这说明上一轮其实已经下完了，
    /// 只是没来得及改名。这时从头重下一遍，不能直接报错。
    /// </summary>
    public async Task<string> DownloadAsync(
        ReleaseAsset asset,
        string destination,
        IProgress<DownloadProgress>? progress = null,
        CancellationToken ct = default)
    {
        var partPath = destination + ".part";
        Directory.CreateDirectory(Path.GetDirectoryName(destination) ?? AppContext.BaseDirectory);

        long existing = File.Exists(partPath) ? new FileInfo(partPath).Length : 0;

        HttpResponseMessage response;
        using (var request = new HttpRequestMessage(HttpMethod.Get, asset.DownloadUrl))
        {
            if (existing > 0)
                request.Headers.Range = new System.Net.Http.Headers.RangeHeaderValue(existing, null);

            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);

            if (response.StatusCode == System.Net.HttpStatusCode.RequestedRangeNotSatisfiable)
            {
                // 416：本地已经比服务器上的文件还大 → 放弃续传，从头来
                response.Dispose();
                existing = 0;
                response = await _http.GetAsync(asset.DownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct)
                    .ConfigureAwait(false);
            }
        }
        using (response)
        {
            response.EnsureSuccessStatusCode();

            // 服务端不支持续传时，从头写。
            var append = existing > 0 && response.StatusCode == System.Net.HttpStatusCode.PartialContent;
            if (!append) existing = 0;

            var total = response.Content.Headers.ContentLength.GetValueOrDefault() + (append ? existing : 0);
            var mode = append ? FileMode.Append : FileMode.Create;

            long received = existing;
            {
                // 注意：写完必须先关掉文件流再改名。
                // Windows 上改名需要对文件有 DELETE 权限，
                // 而打开时的 FileShare.Read 不包含 FileShare.Delete →
                // 文件还开着就 File.Move 会抛“另一个进程正在使用此文件”。
                await using var fs = new FileStream(partPath, mode, FileAccess.Write, FileShare.Read, 128 * 1024, useAsync: true);
                await using var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);

                var buffer = new byte[128 * 1024];
                int read;
                while ((read = await stream.ReadAsync(buffer.AsMemory(), ct).ConfigureAwait(false)) > 0)
                {
                    await fs.WriteAsync(buffer.AsMemory(0, read), ct).ConfigureAwait(false);
                    received += read;
                    var percent = total > 0 ? (int)Math.Min(100, received * 100 / total) : -1;
                    progress?.Report(new DownloadProgress(received, total, percent));
                }
            }

            File.Move(partPath, destination, overwrite: true);
            return destination;
        }
    }

    /// <summary>计算文件的 SHA256（小写十六进制）。</summary>
    public static string ComputeSha256(string filePath)
    {
        using var stream = File.OpenRead(filePath);
        return Convert.ToHexString(SHA256.HashData(stream)).ToLowerInvariant();
    }

    /// <summary>
    /// 启动安装程序升级自身。
    ///
    /// 运行中的 exe 无法被替换，所以先起一个后台助手：
    /// 等本进程退出后再执行 msiexec。调用方随后应立即退出应用。
    /// </summary>
    public static void ScheduleInstall(string installerPath, out int helperPid)
    {
        // 用户配置所在目录（安装升级时会被旧版卸载清空，助手进程会先备份再恢复）
        var configDir = "";
        try
        {
            var configPath = ConfigLocator.ResolveConfigPath(AppContext.BaseDirectory);
            configDir = Path.GetDirectoryName(configPath) ?? AppContext.BaseDirectory;
        }
        catch
        {
            configDir = AppContext.BaseDirectory;
        }

        UpdateHelper.ScheduleMsiInstall(installerPath, configDir, out helperPid);
    }
}
