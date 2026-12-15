using System;
using System.Collections.Generic;
using System.Linq;
using QuickLauncher.Wpf.Services;
using Xunit;

namespace QuickLauncher.Tests;

/// <summary>
/// 发布附件的匹配规则。
///
/// <para>发布产物有好几个（MSI、安装引导器、增量包、便携版 exe），
/// 更新逻辑靠文件名区分它们。名字一旦改错，更新就会静默地
/// “找不到可用的包”或者“下载错东西”。这里把规则钉死。</para>
/// </summary>
public sealed class ReleaseAssetMatchingTests
{
    private static ReleaseInfo Release(params string[] assetNames) => new(
        TagName: "v1.2.3",
        Version: new Version(1, 2, 3),
        HtmlUrl: "https://example.invalid",
        IsPrerelease: false,
        Assets: assetNames.Select(n => new ReleaseAsset(
            Name: n,
            DownloadUrl: "https://example.invalid/" + n,
            Size: 1,
            Sha256: null)).ToList());

    /// <summary>安装器优先用 MSI（框架依赖后 MSI 只有 0.6MB）。</summary>
    [Fact]
    public void Installer_prefers_the_msi()
    {
        var release = Release(
            "QuickLauncher-Setup-1.2.3.msi",
            "QuickLauncher-Setup.exe",
            "QuickLauncher.exe");

        var installer = UpdateService.FindInstaller(release);

        Assert.NotNull(installer);
        Assert.EndsWith(".msi", installer!.Name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>没有 MSI 时才退到 exe。</summary>
    [Fact]
    public void Installer_falls_back_to_an_exe()
    {
        var release = Release("QuickLauncher-Setup.exe");

        var installer = UpdateService.FindInstaller(release);

        Assert.NotNull(installer);
        Assert.EndsWith(".exe", installer!.Name, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 便携版必须精确匹配 <c>QuickLauncher.exe</c>，
    /// 不能把安装引导器 <c>QuickLauncher-Setup.exe</c> 当成便携版
    /// （引导器是要跑 msiexec 的，不是应用本体）。
    /// </summary>
    [Fact]
    public void Portable_exe_does_not_match_the_bootstrapper()
    {
        var release = Release("QuickLauncher-Setup.exe");

        Assert.Null(AppUpdateService.FindPortableExe(release));
    }

    /// <summary>便携版正常匹配。</summary>
    [Fact]
    public void Portable_exe_matches_the_real_portable()
    {
        var release = Release("QuickLauncher.exe");

        var portable = AppUpdateService.FindPortableExe(release);

        Assert.NotNull(portable);
        Assert.Equal("QuickLauncher.exe", portable!.Name);
    }

    /// <summary>增量包按后缀匹配。</summary>
    [Fact]
    public void App_patch_is_found_by_suffix()
    {
        var release = Release("QuickLauncher-1.2.3-app.zip");

        var patch = AppUpdateService.FindAppPatch(release);

        Assert.NotNull(patch);
        Assert.EndsWith("-app.zip", patch!.Name, StringComparison.OrdinalIgnoreCase);
    }
}
