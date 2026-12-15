using System;
using System.Diagnostics;
using System.Linq;
using System.IO;
using System.Net;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace QuickLauncher.Bootstrapper
{
    /// <summary>
    /// 安装引导器。
    ///
    /// <para>流程：</para>
    /// <list type="number">
    /// <item>把内嵌的 MSI 释放到临时目录；</item>
    /// <item>检测 .NET 10 Desktop Runtime 有没有；</item>
    /// <item>没有就下载官方运行时（30MB 的 MSI，比 60MB 的 exe 小一半）并静默安装；</item>
    /// <item>装好运行时后跑 MSI（MSI 只有 1.5MB）。</item>
    /// </list>
    ///
    /// <para><b>为什么要有这个引导器：</b>
    /// 主程序改成框架依赖发布后，安装包从 58.7MB 降到 1.5MB，
    /// 但机器上得先有 .NET 10 运行时。引导器用 Windows 自带的
    /// .NET Framework 4.8 写成，所以它自己在任何 Windows 10/11 上都能跑。</para>
    /// </summary>
    internal static class Program
    {
        /// <summary>需要的运行时版本。</summary>
        private const string RequiredRuntime = "10.0";

        /// <summary>官方运行时 MSI 的下载位置（用 %ProgramFiles% 之外的固定 CDN 路径）。</summary>
        private const string RuntimeMsiUrl =
            "https://builds.dotnet.microsoft.com/dotnet/WindowsDesktop/10.0.15/windowsdesktop-runtime-10.0.15-win-x64.msi";

        [STAThread]
        private static int Main()
        {
            try
            {
                return Run();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "安装失败：\r\n\r\n" + ex.Message,
                    "Quick Launcher 安装程序",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                return 1;
            }
        }

        private static int Run()
        {
            var workDir = Path.Combine(Path.GetTempPath(), "QuickLauncher-Setup");
            Directory.CreateDirectory(workDir);

            var msiPath = Path.Combine(workDir, "QuickLauncher.msi");
            ExtractEmbeddedMsi(msiPath);

            if (!HasRequiredRuntime())
            {
                var result = ShowRuntimeInstallDialog();
                if (result != DialogResult.Yes) return 1;

                var runtimeMsi = Path.Combine(workDir, "dotnet-runtime.msi");
                DownloadRuntime(runtimeMsi);
                InstallRuntime(runtimeMsi);
            }

            InstallMsi(msiPath);

            TryDelete(workDir);
            return 0;
        }

        /// <summary>把内嵌的 MSI 释放出来。</summary>
        private static void ExtractEmbeddedMsi(string targetPath)
        {
            var assembly = Assembly.GetExecutingAssembly();
            var resourceName = assembly.GetManifestResourceNames()
                .FirstOrDefault(n => n.EndsWith(".msi", StringComparison.OrdinalIgnoreCase));

            if (resourceName == null)
            {
                throw new InvalidOperationException("安装包不完整（缺少内嵌的 MSI）。");
            }

            using (var stream = assembly.GetManifestResourceStream(resourceName))
            using (var file = File.Create(targetPath))
            {
                stream.CopyTo(file);
            }
        }

        /// <summary>检测 .NET 10 Desktop Runtime 是否已安装。</summary>
        private static bool HasRequiredRuntime()
        {
            // Desktop Runtime 装在共享框架目录里（每个版本一个子目录）。
            var roots = new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet", "shared", "Microsoft.WindowsDesktop.App"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "dotnet", "shared", "Microsoft.WindowsDesktop.App"),
            };

            foreach (var root in roots)
            {
                try
                {
                    if (!Directory.Exists(root)) continue;

                    foreach (var dir in Directory.GetDirectories(root))
                    {
                        var version = Path.GetFileName(dir);
                        if (version.StartsWith(RequiredRuntime, StringComparison.OrdinalIgnoreCase))
                        {
                            return true;
                        }
                    }
                }
                catch
                {
                    // 读不到就当没装（下面会走下载流程，最坏情况多下一次）。
                }
            }

            return false;
        }

        private static DialogResult ShowRuntimeInstallDialog()
        {
            return MessageBox.Show(
                "这台电脑还没有安装 .NET 10 桌面运行时，Quick Launcher 需要它才能运行。\r\n\r\n" +
                "是否现在下载并安装？（约 30MB，官方微软服务器）",
                "Quick Launcher 安装程序",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Information);
        }

        /// <summary>下载运行时 MSI，带进度条。</summary>
        private static void DownloadRuntime(string targetPath)
        {
            using (var progress = new ProgressForm("正在下载 .NET 10 桌面运行时…"))
            {
                progress.Show();

                try
                {
                    var request = (HttpWebRequest)WebRequest.Create(RuntimeMsiUrl);
                    request.UserAgent = "QuickLauncher-Setup";
                    request.Timeout = 60000;
                    request.ReadWriteTimeout = 300000;

                    using (var response = (HttpWebResponse)request.GetResponse())
                    using (var input = response.GetResponseStream())
                    using (var output = File.Create(targetPath))
                    {
                        var buffer = new byte[128 * 1024];
                        long total = response.ContentLength;
                        long read = 0;
                        int count;

                        while ((count = input.Read(buffer, 0, buffer.Length)) > 0)
                        {
                            output.Write(buffer, 0, count);
                            read += count;
                            progress.Report(total > 0 ? (int)(read * 100 / total) : 0);
                        }
                    }
                }
                catch (Exception ex)
                {
                    progress.ReportError(ex.Message);
                    throw;
                }
            }
        }

        /// <summary>静默安装运行时。</summary>
        private static void InstallRuntime(string msiPath)
        {
            using (var progress = new ProgressForm("正在安装 .NET 10 桌面运行时…"))
            {
                progress.Show();

                var exitCode = RunMsi(msiPath, "/qn /norestart", progress);
                if (exitCode != 0)
                {
                    progress.ReportError("运行时安装失败（msiexec 退出码 " + exitCode + "）。");
                    throw new InvalidOperationException(
                        "无法安装 .NET 10 桌面运行时（msiexec 退出码 " + exitCode + "）。\r\n\r\n" +
                        "请手动安装后重试：" + RuntimeMsiUrl);
                }
            }
        }

        /// <summary>安装主程序（静默、按用户安装，不需要管理员权限）。</summary>
        private static void InstallMsi(string msiPath)
        {
            using (var progress = new ProgressForm("正在安装 Quick Launcher…"))
            {
                progress.Show();

                // ALLUSERS=2 + MSIINSTALLPERUSER=1：按当前用户装，不需要管理员。
                var exitCode = RunMsi(msiPath, "/qn /norestart ALLUSERS=2 MSIINSTALLPERUSER=1", progress);
                if (exitCode != 0 && exitCode != 3010)
                {
                    progress.ReportError("安装失败（msiexec 退出码 " + exitCode + "）。");
                    throw new InvalidOperationException("安装失败（msiexec 退出码 " + exitCode + "）。");
                }
            }
        }

        private static int RunMsi(string msiPath, string arguments, ProgressForm progress)
        {
            var psi = new ProcessStartInfo
            {
                FileName = "msiexec.exe",
                Arguments = "/i \"" + msiPath + "\" " + arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
            };

            using (var process = Process.Start(psi))
            {
                process.WaitForExit();
                return process.ExitCode;
            }
        }

        private static void TryDelete(string directory)
        {
            try
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
            catch
            {
                // 临时文件清不掉不影响使用。
            }
        }
    }
}
