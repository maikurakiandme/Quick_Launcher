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

        CheckUpdateCommand = new RelayCommand(async _ => await CheckUpdateAsync(), _ => !IsUpdating);
        OpenReleasesCommand = new RelayCommand(_ => OpenReleases());
        OpenConfigFolderCommand = new RelayCommand(_ => OpenConfigFolder());
    }

    public IReadOnlyList<ThemeOption> ThemeOptions { get; }

    /// <summary>当前版本号，例如 v1.1.0。</summary>
    public string VersionText => AppVersion.Text;

    /// <summary>配置文件位置。</summary>
    public string ConfigPathText => ConfigLocator.ResolveConfigPath(AppContext.BaseDirectory);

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
    public RelayCommand OpenConfigFolderCommand { get; }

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

    private void OpenConfigFolder()
    {
        try
        {
            var path = ConfigPathText;
            var dir = Path.GetDirectoryName(path);
            if (string.IsNullOrEmpty(dir)) return;
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"")
            {
                UseShellExecute = true,
            });
        }
        catch
        {
            // 忽略。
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

            var answer = System.Windows.MessageBox.Show(
                Strings.Fmt(Strings.UpdateConfirmInstall, release.TagName),
                Strings.SectionAbout,
                MessageBoxButton.YesNo,
                MessageBoxImage.Question);
            if (answer != MessageBoxResult.Yes) return;

            UpdateStatusText = Strings.Fmt(Strings.UpdateInstalling, release.TagName);

            UpdateService.ScheduleInstall(destination, out _);

            // 退出应用，让安装程序替换文件。
            Application.Current.Shutdown();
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
