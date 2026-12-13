using System.Windows;

namespace QuickLauncher.Wpf.Views;

/// <summary>
/// Fluent 风格的输入对话框（替代 Microsoft.VisualBasic.Interaction.InputBox）。
///
/// 老的 InputBox 是 WinForms 的系统弹窗，和本应用的 Fluent 界面完全不搭，
/// 而且不跟随主题。这里自己做一个，样式全部走 Theme/Controls.xaml。
/// </summary>
public partial class TextInputDialog : Window
{
    public TextInputDialog()
    {
        InitializeComponent();

        Loaded += (_, _) =>
        {
            InputBox.Focus();
            InputBox.SelectAll();
        };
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

    /// <summary>输入框里的初始内容。</summary>
    public string InputText
    {
        get => InputBox.Text;
        set => InputBox.Text = value;
    }

    /// <summary>用户确认后的输入内容（去掉首尾空白）。</summary>
    public string? ResultText { get; private set; }

    private void OnOkClick(object sender, RoutedEventArgs e)
    {
        var text = InputBox.Text.Trim();
        if (text.Length == 0)
        {
            // 空名字没有意义：留在对话框里，不关闭。
            InputBox.Focus();
            return;
        }

        ResultText = text;
        DialogResult = true;
    }
}
