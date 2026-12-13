using System;
using System.IO;
using System.Linq;
using QuickLauncher.Wpf.Services;
using Xunit;

namespace QuickLauncher.Tests;

/// <summary>
/// 增量更新：app 清单、覆盖计划、整包回退的判定。
///
/// 这些是「63MB 全量下载」改成「几百 KB 增量」的核心逻辑，
/// 每一处判断错了都可能让用户装到坏文件，所以逐条覆盖。
/// </summary>
public sealed class IncrementalUpdateTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "ql-inc-" + Guid.NewGuid().ToString("N"));

    public IncrementalUpdateTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch { /* best effort */ }
    }

    /// <summary>造一个假的「安装目录」：app 文件 + 运行时文件。</summary>
    private string MakeInstallDir(string dllContent, string runtimeVersion)
    {
        var dir = Path.Combine(_dir, "install");
        Directory.CreateDirectory(dir);

        var baseName = AppManifest.AppBaseName;
        File.WriteAllText(Path.Combine(dir, baseName + ".dll"), dllContent);
        File.WriteAllText(Path.Combine(dir, baseName + ".exe"), "apphost");
        File.WriteAllText(Path.Combine(dir, baseName + ".deps.json"), "{}");
        File.WriteAllText(Path.Combine(dir, baseName + ".runtimeconfig.json"), "{}");
        File.WriteAllText(Path.Combine(dir, "app.ico"), "icon");
        File.WriteAllText(Path.Combine(dir, "folders.example.json"), "{}");
        // 假装有个运行时文件（内容决定运行时标识）
        File.WriteAllText(Path.Combine(dir, "coreclr.dll"), runtimeVersion);

        var manifest = AppManifest.Build(dir, "1.2.0");
        manifest.Save(Path.Combine(dir, AppManifest.FileName));
        return dir;
    }

    /// <summary>造一个假的「新版 payload 目录」。</summary>
    private string MakePayloadDir(string dllContent, string runtimeVersion, string version = "1.3.0")
    {
        var dir = Path.Combine(_dir, "payload");
        Directory.CreateDirectory(dir);

        var baseName = AppManifest.AppBaseName;
        File.WriteAllText(Path.Combine(dir, baseName + ".dll"), dllContent);
        File.WriteAllText(Path.Combine(dir, baseName + ".exe"), "apphost");
        File.WriteAllText(Path.Combine(dir, baseName + ".deps.json"), "{}");
        File.WriteAllText(Path.Combine(dir, baseName + ".runtimeconfig.json"), "{}");
        File.WriteAllText(Path.Combine(dir, "app.ico"), "icon");
        File.WriteAllText(Path.Combine(dir, "folders.example.json"), "{}");
        File.WriteAllText(Path.Combine(dir, "coreclr.dll"), runtimeVersion);

        var manifest = AppManifest.Build(dir, version);
        manifest.Save(Path.Combine(dir, AppManifest.FileName));
        return dir;
    }

    [Fact]
    public void Manifest_only_covers_the_app_files()
    {
        var dir = MakeInstallDir("dll-v1", "10.0.1");

        var manifest = AppManifest.Load(Path.Combine(dir, AppManifest.FileName));

        Assert.NotNull(manifest);
        var names = manifest!.Files.Select(f => f.Name).ToList();

        // app 自己的文件在清单里
        Assert.Contains(AppManifest.AppBaseName + ".dll", names);
        Assert.Contains(AppManifest.AppBaseName + ".exe", names);
        Assert.Contains("app.ico", names);

        // 运行时文件不在清单里（增量更新不碰它）
        Assert.DoesNotContain("coreclr.dll", names);

        // 清单本身也不在清单里
        Assert.DoesNotContain(AppManifest.FileName, names);
    }

    [Fact]
    public void Only_changed_files_are_replaced()
    {
        var install = MakeInstallDir("dll-v1", "10.0.1");
        var payload = MakePayloadDir("dll-v2", "10.0.1");

        var manifest = AppManifest.Load(Path.Combine(payload, AppManifest.FileName))!;
        var plan = AppUpdateService.BuildPlan(payload, install, manifest);

        Assert.NotNull(plan);
        // 只有 dll 变了（外加清单本身）
        Assert.Contains(AppManifest.AppBaseName + ".dll", plan!.Files);
        Assert.DoesNotContain(AppManifest.AppBaseName + ".exe", plan.Files);
        Assert.Contains(AppManifest.FileName, plan.Files);
        Assert.False(plan.IsEmpty);
        Assert.Equal("1.3.0", plan.Version);
    }

    [Fact]
    public void The_local_manifest_is_refreshed_so_the_next_check_sees_the_new_state()
    {
        var install = MakeInstallDir("dll-v1", "10.0.1");
        var payload = MakePayloadDir("dll-v2", "10.0.1");

        var manifest = AppManifest.Load(Path.Combine(payload, AppManifest.FileName))!;
        var plan = AppUpdateService.BuildPlan(payload, install, manifest);

        Assert.NotNull(plan);
        Assert.Contains(AppManifest.FileName, plan!.Files);

        // 模拟覆盖：把新清单放过去
        File.Copy(Path.Combine(payload, AppManifest.FileName),
                  Path.Combine(install, AppManifest.FileName), overwrite: true);

        // 再算一次 → 没有文件需要换了
        var again = AppUpdateService.BuildPlan(payload, install, manifest);
        Assert.NotNull(again);
        Assert.True(again!.IsEmpty);
    }

    [Fact]
    public void Identical_payload_needs_no_replacement()
    {
        var install = MakeInstallDir("dll-v1", "10.0.1");
        // 同样的内容 + 同样的版本 → 连清单都不用换
        var payload = MakePayloadDir("dll-v1", "10.0.1", version: "1.2.0");

        var manifest = AppManifest.Load(Path.Combine(payload, AppManifest.FileName))!;
        var plan = AppUpdateService.BuildPlan(payload, install, manifest);

        Assert.NotNull(plan);
        Assert.True(plan!.IsEmpty);
    }

    [Fact]
    public void A_different_runtime_falls_back_to_the_full_installer()
    {
        var install = MakeInstallDir("dll-v1", "10.0.1");
        var payload = MakePayloadDir("dll-v2", "10.0.9");

        var manifest = AppManifest.Load(Path.Combine(payload, AppManifest.FileName))!;
        var plan = AppUpdateService.BuildPlan(payload, install, manifest);

        // 运行时不一样 → 增量覆盖不了 → null → 调用方回退整包 MSI
        Assert.Null(plan);
    }

    [Fact]
    public void A_tampered_payload_is_rejected()
    {
        var install = MakeInstallDir("dll-v1", "10.0.1");
        var payload = MakePayloadDir("dll-v2", "10.0.1");

        var manifest = AppManifest.Load(Path.Combine(payload, AppManifest.FileName))!;

        // 清单算完之后再改文件 → 哈希对不上 → 拒绝
        File.WriteAllText(Path.Combine(payload, AppManifest.AppBaseName + ".dll"), "tampered");

        var plan = AppUpdateService.BuildPlan(payload, install, manifest);
        Assert.Null(plan);
    }

    [Fact]
    public void Split_layout_is_detected_by_the_presence_of_the_app_dll()
    {
        var install = MakeInstallDir("dll-v1", "10.0.1");
        Assert.True(AppUpdateService.IsSplitLayout(install));

        var portable = Path.Combine(_dir, "portable");
        Directory.CreateDirectory(portable);
        File.WriteAllText(Path.Combine(portable, AppManifest.AppBaseName + ".exe"), "single file");
        Assert.False(AppUpdateService.IsSplitLayout(portable));
    }

    [Fact]
    public void The_patch_asset_is_found_by_its_suffix()
    {        var release = UpdateService.ParseRelease("""
        {
          "tag_name": "v1.3.0",
          "assets": [
            { "name": "QuickLauncher-Setup-1.3.0.msi", "browser_download_url": "https://x/setup.msi", "size": 1 },
            { "name": "QuickLauncher-1.3.0-app.zip", "browser_download_url": "https://x/app.zip", "size": 2 },
            { "name": "QuickLauncher.exe", "browser_download_url": "https://x/p.exe", "size": 3 }
          ]
        }
        """);

        var patch = AppUpdateService.FindAppPatch(release);
        Assert.NotNull(patch);
        Assert.EndsWith("-app.zip", patch!.Name);

        var portable = AppUpdateService.FindPortableExe(release);
        Assert.NotNull(portable);
        Assert.EndsWith(".exe", portable!.Name);
    }

    [Fact]
    public async Task A_failed_download_is_reported_instead_of_falling_back_to_the_full_installer()
    {
        var install = MakeInstallDir("dll-v1", "10.0.1");
        var handler = new ThrowingHandler();
        var service = new UpdateService(new System.Net.Http.HttpClient(handler));

        var asset = new ReleaseAsset("app.zip", "https://example.com/app.zip", 100, null);
        var result = await AppUpdateService.PreparePatchAsync(service, asset, install, null, default);

        // 必须是 Failed：调用方据此直接报错，而不是默默去下 58MB 的整包
        Assert.Equal(PatchStatus.Failed, result.Status);
        Assert.NotNull(result.Error);
    }

    /// <summary>总是失败的假服务器。</summary>
    private sealed class ThrowingHandler : System.Net.Http.HttpMessageHandler
    {
        protected override Task<System.Net.Http.HttpResponseMessage> SendAsync(
            System.Net.Http.HttpRequestMessage request, System.Threading.CancellationToken ct)
            => throw new System.Net.Http.HttpRequestException("network is down");
    }
}
