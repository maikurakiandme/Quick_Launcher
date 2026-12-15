using System;
using System.Drawing;
using System.Windows.Forms;

namespace QuickLauncher.Bootstrapper
{
    /// <summary>
    /// 下载 / 安装过程中的进度窗口。
    ///
    /// <para>用 WinForms 而不是 WPF：引导器跑在“可能连 .NET 都没有”的机器上，
    /// WinForms 是 .NET Framework 4.8 自带的，开箱即用，不需要额外运行时。</para>
    /// </summary>
    internal sealed class ProgressForm : Form
    {
        private readonly Label _status = new Label();
        private readonly ProgressBar _bar = new ProgressBar();
        private readonly Button _cancel = new Button();

        public ProgressForm(string message)
        {
            Text = "Quick Launcher 安装程序";
            FormBorderStyle = FormBorderStyle.FixedDialog;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(420, 118);
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;

            _status.Text = message;
            _status.AutoSize = false;
            _status.Location = new Point(16, 16);
            _status.Size = new Size(388, 32);

            _bar.Location = new Point(16, 56);
            _bar.Size = new Size(388, 22);
            _bar.Style = ProgressBarStyle.Continuous;

            _cancel.Text = "取消";
            _cancel.Location = new Point(329, 86);
            _cancel.Size = new Size(75, 23);
            _cancel.Click += (s, e) =>
            {
                // 取消按钮：关闭窗口。真正的取消逻辑不在这里——
                // 下载/安装在同步流程里跑（对引导器来说不复杂），
                // 关窗后外层会抛异常并报错。
                Close();
            };

            Controls.AddRange(new Control[] { _status, _bar, _cancel });
        }

        /// <summary>更新进度（0-100）。</summary>
        public void Report(int percent)
        {
            if (IsDisposed) return;
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action(() => Report(percent))); }
                catch { /* 窗口已关 */ }
                return;
            }

            _bar.Style = percent > 0 ? ProgressBarStyle.Continuous : ProgressBarStyle.Marquee;
            _bar.Value = Math.Max(0, Math.Min(100, percent));
            _status.Text = percent > 0
                ? "正在下载 .NET 10 桌面运行时… " + percent + "%"
                : _status.Text;
            Application.DoEvents();
        }

        /// <summary>报错并关掉窗口。</summary>
        public void ReportError(string message)
        {
            if (!IsDisposed)
            {
                try
                {
                    _status.Text = message;
                    _bar.Style = ProgressBarStyle.Continuous;
                    _bar.Value = 0;
                    Application.DoEvents();
                }
                catch { /* ignore */ }
            }
        }
    }
}
