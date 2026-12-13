using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using QuickLauncher.Wpf.Localization;
using QuickLauncher.Wpf.Models;
using QuickLauncher.Wpf.Services;
using QuickLauncher.Wpf.Theme;
using QuickLauncher.Wpf.Views;
using Application = System.Windows.Application;

namespace QuickLauncher.Wpf.ViewModels;

/// <summary>主题下拉框里的一项。</summary>
public sealed class ThemeOption
{
    public ThemeOption(AppTheme mode, string label)
    {
        Mode = mode;
        Label = label;
    }

    public AppTheme Mode { get; }

    public string Label { get; }

    public override string ToString() => Label;
}

/// <summary>
/// 设置窗口的视图模型：外观、启动行为、配置文件位置、检查更新。
/// </summary>
public sealed class SettingsViewModel : ObservableObject
{
    private readonly AppSettings _settings;

    private ThemeOption _themeOption;
    private bool _autoLaunchOnStartup;
    private bool _checkUpdateOnStartup;
    private bool _autoExitAfterLaunch;
    private string _updateStatus = Strings.UpdateIdle;
    private double _updateProgress;
    private bool _isUpdating;

    public SettingsViewModel()
    {
        _settings = SettingsService.Current;

        ThemeOptions = new List<ThemeOption>
        {
            new(AppTheme.System, Strings.ThemeSystem),
            new(AppTheme.Light, Strings.ThemeLight),
            new(AppTheme.Dark, Strings.ThemeDark),
        };

        _themeOption = ThemeOptions.FirstOrDefault(o => o.Mode == _settings.Theme) ?? ThemeOptions[0];
        _autoLaunchOnStartup = _settings.AutoLaunchOnStartup;
        _checkUpdateOnStartup = _settings.CheckUpdateOnStartup;
        _autoExitAfterLaunch = _settings.AutoExitAfterLaunch;

        CheckUpdateCommand = new RelayCommand(async _ => await CheckUpdateAsync(), _ => !IsUpdating);
        OpenReleasesCommand = new RelayCommand(_ => OpenReleases());
    }

    public IReadOnlyList<ThemeOption> ThemeOptions { get; }

    /// <summary>当前版本号，例如 v1.1.0。</summary>
    public string VersionText => AppVersion.Text;

    /// <summary>主题选择（切换后立即生效并保存）。</summary>
    public ThemeOption ThemeOption
    {
        get => _themeOption;
        set
        {
            if (value is null || !SetField(ref _themeOption, value)) return;
            _settings.Theme = value.Mode;
            ThemeManager.Apply(value.Mode);
            SaveSettings();
        }
    }

    /// <summary>启动时自动打开上次分组。</summary>
    public bool AutoLaunchOnStartup
    {
        get => _autoLaunchOnStartup;
        set
        {
            if (SetField(ref _autoLaunchOnStartup, value))
            {
                _settings.AutoLaunchOnStartup = value;
                SaveSettings();
            }
        }
    }

    /// <summary>启动时自动检查更新。</summary>
    public bool CheckUpdateOnStartup
    {
        get => _checkUpdateOnStartup;
        set
        {
            if (SetField(ref _checkUpdateOnStartup, value))
            {
                _settings.CheckUpdateOnStartup = value;
                SaveSettings();
            }
        }
    }

    /// <summary>启动（开 Tab）完成后自动退出程序。</summary>
    public bool AutoExitAfterLaunch
    {
        get => _autoExitAfterLaunch;
        set
        {
            if (SetField(ref _autoExitAfterLaunch, value))
            {
                _settings.AutoExitAfterLaunch = value;
                SaveSettings();
            }
        }
    }

    /// <summary>更新状态文案。</summary>
    public string UpdateStatusText
    {
        get => _updateStatus;
        private set => SetField(ref _updateStatus, value);
    }

    /// <summary>下载进度 0-100。</summary>
    public double UpdateProgress
    {
        get => _updateProgress;
        private set => SetField(ref _updateProgress, value);
    }

    /// <summary>更新进行中。</summary>
    public bool IsUpdating
    {
        get => _isUpdating;
        private set
        {
            if (SetField(ref _isUpdating, value))
                CommandManager.InvalidateRequerySuggested();
        }
    }

    public RelayCommand CheckUpdateCommand { get; }
    public RelayCommand OpenReleasesCommand { get; }

    private static void SaveSettings()
    {
        try
        {
            SettingsService.Save(SettingsService.Current);
        }
        catch
        {
            // 设置保存失败不该让界面崩掉。
        }
    }

    private void OpenReleases()
    {
        try
        {
            Process.Start(new ProcessStartInfo("https://github.com/maikurakiandme/Quick_Launcher/releases")
            {
                UseShellExecute = true,
            });
        }
        catch
        {
            // 打不开浏览器就算了。
        }
    }

    /// <summary>
    /// 检查 GitHub Releases → 下载安装包 → 校验 SHA256 → 交给 msiexec 静默升级。
    /// </summary>
    private async Task CheckUpdateAsync()
    {
        IsUpdating = true;
        UpdateProgress = 0;
        UpdateStatusText = Strings.UpdateChecking;

        var current = AppVersion.Current;
        try
        {
            var service = new UpdateService();
            var release = await service.GetLatestAsync().ConfigureAwait(true);

            if (!UpdateService.IsNewer(current, release.Version))
            {
                UpdateStatusText = Strings.Fmt(Strings.UpdateUpToDate, AppVersion.Text);
                return;
            }

            // 优先走增量：只换 app 自己的那几个文件（几百 KB），不动 .NET 运行时。
            var installDir = AppContext.BaseDirectory;
            var (outcome, patch) = await PrepareIncrementalAsync(service, release, installDir).ConfigureAwait(true);

            // 下载/校验失败 -> 状态栏已经写了原因，就此打住。
            // 绝不能在这里退成整包：一次网络抖动不该变成 55MB 的下载。
            if (outcome == IncrementalOutcome.Failed) return;

            if (outcome == IncrementalOutcome.Ready && patch is not null)
            {
                if (patch.IsEmpty)
                {
                    UpdateStatusText = Strings.UpdateAlreadyLatest;
                    return;
                }

                var confirm = DialogHelper.ShowConfirm(
                    Strings.SectionAbout,
                    Strings.Fmt(Strings.UpdateConfirmPatch, release.TagName, patch.Files.Count, FormatSize(patch.TotalBytes)),
                    Strings.DlgOk);
                if (!confirm) return;

                UpdateStatusText = Strings.UpdateApplyingPatch;
                UpdateHelper.Schedule(patch, out _);

                // 退出应用，助手进程接手覆盖文件并重启。
                Application.Current.Shutdown();
                return;
            }

            // 回退：整包安装（运行时变了 / 没有增量包）。
            await ApplyFullInstallerAsync(service, release).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            UpdateStatusText = Strings.StatusStopped;
        }
        catch (Exception ex)
        {
            UpdateStatusText = Strings.Fmt(Strings.UpdateFailed, ex.Message);
        }
        finally
        {
            IsUpdating = false;
        }
    }

    /// <summary>增量更新的三种结局。</summary>
    private enum IncrementalOutcome
    {
        /// <summary>算出了替换计划，可以直接应用。</summary>
        Ready,
        /// <summary>没有增量包可用（运行时变了 / 发布里没带）-> 走整包 MSI。</summary>
        NotAvailable,
        /// <summary>下载或校验失败 -> 报错停下，**不要**退成整包。</summary>
        Failed,
    }

    /// <summary>
    /// 准备增量更新。
    ///
    /// 返回 null 表示「没有增量包可用」（该走整包 MSI）；
    /// 下载/校验出错时直接把错误告诉用户——
    /// **不要**默默退回整包，那样一个网络错误会变成 58MB 的下载。
    /// </summary>
    private async Task<(IncrementalOutcome Outcome, AppUpdatePlan? Plan)> PrepareIncrementalAsync(
        UpdateService service, ReleaseInfo release, string installDir)
    {
        var progress = new Progress<DownloadProgress>(p =>
        {
            UpdateProgress = p.Percent >= 0 ? p.Percent : 0;
            UpdateStatusText = Strings.Fmt(Strings.UpdateDownloading, "app", p.Percent);
        });

        if (AppUpdateService.IsSplitLayout(installDir))
        {
            // 安装版：app 代码是独立文件 → 只替换它
            var patchAsset = AppUpdateService.FindAppPatch(release);
            if (patchAsset is null) return (IncrementalOutcome.NotAvailable, null);

            UpdateStatusText = Strings.Fmt(Strings.UpdatePreparingPatch, patchAsset.Name, FormatSize(patchAsset.Size));
            var result = await AppUpdateService.PreparePatchAsync(service, patchAsset, installDir, progress, default)
                .ConfigureAwait(true);

            switch (result.Status)
            {
                case PatchStatus.Ok:
                    return (IncrementalOutcome.Ready, result.Plan);

                case PatchStatus.Failed:
                    // 网络/包的问题：报错就停，不要退成 58MB 整包下载
                    UpdateStatusText = Strings.Fmt(Strings.UpdateFailed, result.Error ?? "");
                    return (IncrementalOutcome.Failed, null);

                default:
                    UpdateStatusText = Strings.UpdatePatchFallback;
                    return (IncrementalOutcome.NotAvailable, null);
            }
        }

        // 单文件便携版：没有独立 dll，只能整包替换 exe
        var portable = AppUpdateService.FindPortableExe(release);
        if (portable is null) return (IncrementalOutcome.NotAvailable, null);

        UpdateStatusText = Strings.Fmt(Strings.UpdatePreparingPatch, portable.Name, FormatSize(portable.Size));
        var portableResult = await AppUpdateService.PreparePortableAsync(service, portable, installDir, progress, default)
            .ConfigureAwait(true);
        return (IncrementalOutcome.Ready, portableResult);
    }

    /// <summary>回退路径：下载完整 MSI 并静默安装。</summary>
    private async Task ApplyFullInstallerAsync(UpdateService service, ReleaseInfo release)
    {
        var asset = UpdateService.FindInstaller(release);
        if (asset is null)
        {
            UpdateStatusText = Strings.UpdateNoAsset;
            return;
        }

        UpdateStatusText = Strings.Fmt(Strings.UpdateAvailable, release.TagName);

        var targetDir = Path.Combine(Path.GetTempPath(), "QuickLauncher");
        var destination = Path.Combine(targetDir, asset.Name);

        var progress = new Progress<DownloadProgress>(p =>
        {
            UpdateProgress = p.Percent >= 0 ? p.Percent : 0;
            UpdateStatusText = p.Percent >= 0
                ? Strings.Fmt(Strings.UpdateDownloading, asset.Name, p.Percent)
                : Strings.Fmt(Strings.UpdateDownloading, asset.Name, 0);
        });

        await service.DownloadAsync(asset, destination, progress).ConfigureAwait(true);

        UpdateStatusText = Strings.UpdateVerifying;
        if (!string.IsNullOrWhiteSpace(asset.Sha256))
        {
            var actual = UpdateService.ComputeSha256(destination);
            if (!actual.Equals(asset.Sha256, StringComparison.OrdinalIgnoreCase))
            {
                UpdateStatusText = Strings.Fmt(Strings.UpdateFailed, "SHA256 校验不通过，已放弃安装。");
                return;
            }
        }

        UpdateStatusText = Strings.UpdateVerified;

        var answer = DialogHelper.ShowConfirm(
            Strings.SectionAbout,
            Strings.Fmt(Strings.UpdateConfirmInstall, release.TagName),
            Strings.DlgOk);
        if (!answer) return;

        UpdateStatusText = Strings.Fmt(Strings.UpdateInstalling, release.TagName);

        UpdateService.ScheduleInstall(destination, out _);

        // 退出应用，让安装程序替换文件。
        Application.Current.Shutdown();
    }

    /// <summary>把字节数写成人类看得懂的体积。</summary>
    internal static string FormatSize(long bytes)
    {
        if (bytes <= 0) return "0 KB";
        if (bytes < 1024 * 1024) return $"{bytes / 1024.0:0.#} KB";
        return $"{bytes / (1024.0 * 1024.0):0.#} MB";
    }

    private static Version ParseCurrentVersion()
    {
        var text = Assembly.GetExecutingAssembly()
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? Assembly.GetExecutingAssembly().GetName().Version?.ToString()
            ?? "0.0.0";

        // InformationalVersion 可能带 "+commit" 后缀，去掉。
        var plus = text.IndexOf('+');
        if (plus > 0) text = text[..plus];

        return UpdateService.ParseVersion(text) ?? new Version(0, 0, 0);
    }
}
