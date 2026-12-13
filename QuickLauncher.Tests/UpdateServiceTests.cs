using System;
using QuickLauncher.Wpf.Services;
using Xunit;

namespace QuickLauncher.Tests;

/// <summary>更新逻辑：版本解析、发布信息解析、版本比较、安装包挑选。</summary>
public sealed class UpdateServiceTests
{
    [Theory]
    [InlineData("v1.2.3", 1, 2, 3)]
    [InlineData("1.2.3", 1, 2, 3)]
    [InlineData("v2.0", 2, 0, 0)]
    [InlineData("v1.1.0-beta.1", 1, 1, 0)]
    public void Parses_tags_into_versions(string tag, int major, int minor, int build)
    {
        var version = UpdateService.ParseVersion(tag);

        Assert.NotNull(version);
        Assert.Equal(major, version!.Major);
        Assert.Equal(minor, version.Minor);
        Assert.Equal(build, version.Build);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-version")]
    public void Rejects_garbage_tags(string? tag)
    {
        Assert.Null(UpdateService.ParseVersion(tag));
    }

    [Fact]
    public void Newer_versions_are_detected()
    {
        Assert.True(UpdateService.IsNewer(new Version(1, 0, 0), new Version(1, 0, 1)));
        Assert.True(UpdateService.IsNewer(new Version(1, 0, 0), new Version(1, 1, 0)));
        Assert.True(UpdateService.IsNewer(new Version(1, 0, 0), new Version(2, 0, 0)));

        Assert.False(UpdateService.IsNewer(new Version(1, 0, 0), new Version(1, 0, 0)));
        Assert.False(UpdateService.IsNewer(new Version(1, 1, 0), new Version(1, 0, 0)));
    }

    [Fact]
    public void Parses_a_release_with_assets_and_digests()
    {
        const string json = """
        {
          "tag_name": "v1.2.0",
          "html_url": "https://github.com/maikurakiandme/Quick_Launcher/releases/tag/v1.2.0",
          "prerelease": false,
          "assets": [
            {
              "name": "QuickLauncher-Setup-1.2.0.msi",
              "browser_download_url": "https://example.com/setup.msi",
              "size": 1234,
              "digest": "sha256:abcdef"
            },
            {
              "name": "QuickLauncher.exe",
              "browser_download_url": "https://example.com/portable.exe",
              "size": 42,
              "digest": null
            }
          ]
        }
        """;

        var release = UpdateService.ParseRelease(json);

        Assert.Equal("v1.2.0", release.TagName);
        Assert.Equal(new Version(1, 2, 0), release.Version);
        Assert.False(release.IsPrerelease);
        Assert.Equal(2, release.Assets.Count);
        Assert.Equal("abcdef", release.Assets[0].Sha256);
        Assert.Null(release.Assets[1].Sha256);
    }

    [Fact]
    public void Prefers_the_msi_installer()
    {
        const string json = """
        {
          "tag_name": "v1.2.0",
          "assets": [
            { "name": "QuickLauncher.exe", "browser_download_url": "https://example.com/p.exe", "size": 1 },
            { "name": "QuickLauncher-Setup-1.2.0.msi", "browser_download_url": "https://example.com/s.msi", "size": 2 }
          ]
        }
        """;

        var release = UpdateService.ParseRelease(json);
        var installer = UpdateService.FindInstaller(release);

        Assert.NotNull(installer);
        Assert.EndsWith(".msi", installer!.Name, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Falls_back_to_the_portable_exe_when_there_is_no_msi()
    {
        const string json = """
        {
          "tag_name": "v1.2.0",
          "assets": [ { "name": "QuickLauncher.exe", "browser_download_url": "https://example.com/p.exe", "size": 1 } ]
        }
        """;

        var release = UpdateService.ParseRelease(json);
        var installer = UpdateService.FindInstaller(release);

        Assert.NotNull(installer);
        Assert.EndsWith(".exe", installer!.Name, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Reports_no_installer_for_a_release_without_assets()
    {
        const string json = """{ "tag_name": "v1.2.0", "assets": [] }""";

        var release = UpdateService.ParseRelease(json);

        Assert.Null(UpdateService.FindInstaller(release));
    }
}
