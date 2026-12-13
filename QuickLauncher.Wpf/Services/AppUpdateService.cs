using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace QuickLauncher.Wpf.Services;

/// <summary>一次增量更新的执行计划：把哪些文件从哪儿覆盖到哪儿。</summary>
public sealed class AppUpdatePlan
{
    /// <summary>新文件所在目录（解压出来的 payload 目录）。</summary>
    public string SourceDir { get; init; } = "";

    /// <summary>目标目录（当前安装目录）。</summary>
    public string TargetDir { get; init; } = "";

    /// <summary>要覆盖的文件名（相对 TargetDir）。</summary>
    public IReadOnlyList<string> Files { get; init; } = Array.Empty<string>();

    /// <summary>更新完成后要重新启动的可执行文件。</summary>
    public string ExePath { get; init; } = "";

    /// <summary>目标版本。</summary>
    public string Version { get; init; } = "";

    /// <summary>覆盖文件的总字节数。</summary>
    public long TotalBytes { get; init; }

    /// <summary>是否没有任何文件需要替换（说明已经是最新代码）。</summary>
    public bool IsEmpty => Files.Count == 0;
}

/// <summary>增量更新的结果状态。</summary>
public enum PatchStatus
{
    /// <summary>成功算出替换计划。</summary>
    Ok,

    /// <summary>没有增量包可用（运行时变了 / 发布里没带）——需要整包安装。</summary>
    NotAvailable,

    /// <summary>下载或校验失败——是网络/包的问题，不应该自动退成 58MB 整包下载。</summary>
    Failed,
}

/// <summary>增量更新的结果。</summary>
public sealed class PatchResult
{
    public PatchStatus Status { get; init; }
    public AppUpdatePlan? Plan { get; init; }
    public string? Error { get; init; }

    public static PatchResult Ok(AppUpdatePlan plan) => new() { Status = PatchStatus.Ok, Plan = plan };
    public static PatchResult NotAvailable() => new() { Status = PatchStatus.NotAvailable };
    public static PatchResult Failed(string error) => new() { Status = PatchStatus.Failed, Error = error };
}

/// <summary>
/// 增量更新：只替换 app 自己的那几个文件（几百 KB），不动 .NET 运行时。
///
/// 前提：安装版必须是「apphost + app dll + 运行时文件」的目录布局——
/// app 代码必须独立成文件，才能被单独替换。
/// 单文件便携版没有独立的 dll，走不了这条路（退回整包替换 exe）。
/// </summary>
public static class AppUpdateService
{
    /// <summary>增量包的文件名后缀，例如 QuickLauncher-1.2.0-app.zip。</summary>
    public const string PatchSuffix = "-app.zip";

    /// <summary>当前是不是「可增量更新」的目录布局。</summary>
    public static bool IsSplitLayout(string directory)
    {
        try
        {
            return File.Exists(Path.Combine(directory, AppManifest.AppBaseName + ".dll"));
        }
        catch
        {
            return false;
        }
    }

    /// <summary>在发布附件里找增量包。</summary>
    public static ReleaseAsset? FindAppPatch(ReleaseInfo release)
        => release.Assets.FirstOrDefault(a =>
            a.Name.EndsWith(PatchSuffix, StringComparison.OrdinalIgnoreCase));

    /// <summary>在发布附件里找便携版单文件 exe。</summary>
    public static ReleaseAsset? FindPortableExe(ReleaseInfo release)
        => release.Assets.FirstOrDefault(a =>
            a.Name.Equals(AppManifest.AppBaseName + ".exe", StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// 下载增量包 → 解压 → 校验 → 算出要覆盖哪些文件。
    ///
    /// 返回 NotAvailable = 没这个增量包 / 运行时变了（调用方可以退到整包 MSI）；
    /// 返回 Failed = 下载或校验出错（**不要**退到整包，那会白下 58MB，
    /// 直接把错误告诉用户）。
    /// </summary>
    public static async Task<PatchResult> PreparePatchAsync(
        UpdateService service,
        ReleaseAsset asset,
        string installDir,
        IProgress<DownloadProgress>? progress,
        CancellationToken ct)
    {
        var workDir = Path.Combine(Path.GetTempPath(), "QuickLauncher", "patch-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);

        try
        {
            var zipPath = Path.Combine(workDir, asset.Name);
            await service.DownloadAsync(asset, zipPath, progress, ct).ConfigureAwait(false);

            var sourceDir = Path.Combine(workDir, "payload");
            ZipFile.ExtractToDirectory(zipPath, sourceDir, overwriteFiles: true);

            var manifest = AppManifest.Load(Path.Combine(sourceDir, AppManifest.FileName));
            if (manifest is null) return PatchResult.NotAvailable();

            var plan = BuildPlan(sourceDir, installDir, manifest);
            return plan is null ? PatchResult.NotAvailable() : PatchResult.Ok(plan);
        }
        catch (Exception ex)
        {
            // 下载失败：临时目录可以扔了
            TryDelete(workDir);
            return PatchResult.Failed(ex.Message);
        }
    }

    private static void TryDelete(string dir)
    {
        try
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
        catch
        {
            // 临时目录清不掉不影响主流程。
        }
    }

    /// <summary>
    /// 算出要覆盖哪些文件。
    ///
    /// 三道关：
    /// 1. 运行时版本一致（不一致 → 增量覆盖不了运行时，回退整包）；
    /// 2. 解压出来的每个文件 sha256 与清单一致（不一致 → 包坏了，回退整包）；
    /// 3. 只挑真正变了的文件覆盖（没变的白拿）。
    /// </summary>
    public static AppUpdatePlan? BuildPlan(string sourceDir, string installDir, AppManifest manifest)
    {
        if (manifest.Files.Count == 0) return null;

        // 运行时对不上 → 增量包覆盖不了运行时，回退整包
        var localRuntime = AppManifest.DetectRuntimeVersion(installDir);
        if (!string.IsNullOrEmpty(localRuntime)
            && !string.Equals(localRuntime, manifest.RuntimeVersion, StringComparison.Ordinal))
        {
            return null;
        }

        // 逐个校验 sha256，并算出真正需要覆盖的文件
        var local = AppManifest.Load(Path.Combine(installDir, AppManifest.FileName));
        var toCopy = new List<string>();
        long total = 0;

        foreach (var file in manifest.Files)
        {
            var src = Path.Combine(sourceDir, file.Name);
            if (!File.Exists(src)) return null;

            var actual = UpdateService.ComputeSha256(src);
            if (!string.Equals(actual, file.Sha256, StringComparison.OrdinalIgnoreCase)) return null;

            var localFile = local?.Find(file.Name);
            if (localFile is null
                || !string.Equals(localFile.Sha256, file.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                toCopy.Add(file.Name);
                total += file.Size;
            }
        }

        // 清单本身也要一起换：不然本地清单永远是旧的，
        // 下次更新会反复认为同一个文件“变了”。
        var manifestName = AppManifest.FileName;
        var newManifest = Path.Combine(sourceDir, manifestName);
        var oldManifest = Path.Combine(installDir, manifestName);
        if (File.Exists(newManifest)
            && (!File.Exists(oldManifest)
                || !string.Equals(
                    UpdateService.ComputeSha256(newManifest),
                    UpdateService.ComputeSha256(oldManifest),
                    StringComparison.OrdinalIgnoreCase)))
        {
            toCopy.Add(manifestName);
            total += new FileInfo(newManifest).Length;
        }

        return new AppUpdatePlan
        {
            SourceDir = sourceDir,
            TargetDir = installDir,
            Files = toCopy,
            ExePath = Path.Combine(installDir, AppManifest.AppBaseName + ".exe"),
            Version = manifest.Version,
            TotalBytes = total,
        };
    }

    /// <summary>
    /// 便携版（单文件）没有独立 dll，只能整包替换 exe。
    /// </summary>
    public static async Task<AppUpdatePlan?> PreparePortableAsync(
        UpdateService service,
        ReleaseAsset asset,
        string installDir,
        IProgress<DownloadProgress>? progress,
        CancellationToken ct)
    {
        var workDir = Path.Combine(Path.GetTempPath(), "QuickLauncher", "portable-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(workDir);

        try
        {
            var exePath = Path.Combine(workDir, asset.Name);
            await service.DownloadAsync(asset, exePath, progress, ct).ConfigureAwait(false);

            var exeName = Path.GetFileName(exePath);
            return new AppUpdatePlan
            {
                SourceDir = workDir,
                TargetDir = installDir,
                Files = new[] { exeName },
                ExePath = Path.Combine(installDir, exeName),
                Version = "",
                TotalBytes = new FileInfo(exePath).Length,
            };
        }
        catch
        {
            return null;
        }
    }
}
