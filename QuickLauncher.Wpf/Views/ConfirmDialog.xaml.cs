using System.Windows;

namespace QuickLauncher.Wpf.Views;

/// <summary>
/// Fluent 风格的确认对话框（替代 System.Windows.MessageBox）。
///
/// MessageBox 是 WinForms 的系统弹窗：不跟随主题、深色模式下还是亮色、
/// 圆角和字号都跟本应用不一致。删分组这种操作用自己的对话框才一致。
/// </summary>
public partial class ConfirmDialog : Window
{
    public ConfirmDialog()
    {
        InitializeComponent();
    }

    /// <summary>对话框标题（同时显示在标题栏和内容区）。</summary>
    public string DialogTitle
    {
        get => TitleTextBlock.Text;
        set
        {
            TitleTextBlock.Text = value;
            Title = value;
        }
    }

    /// <summary>说明文字。</summary>
    public string Message
    {
        get => MessageTextBlock.Text;
        set => MessageTextBlock.Text = value;
    }

    /// <summary>确认按钮上的文字。</summary>
    public string ConfirmText
    {
        get => ConfirmButton.Content as string ?? "";
        set => ConfirmButton.Content = value;
    }

    private void OnConfirmClick(object sender, RoutedEventArgs e) => DialogResult = true;
}
