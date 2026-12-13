using System.Text;
using System.Windows.Forms;

namespace QuickLauncher.Wpf.Services;

public static class SendKeysService
{
    public static void Send(string keys) => SendKeys.SendWait(keys);
    public static void CtrlT() => Send("^t");
    public static void CtrlL() => Send("^l");
    public static void CtrlV() => Send("^v");
    public static void Enter() => Send("{ENTER}");

    /// <summary>
    /// Escape the characters SendKeys treats as special.
    /// Used as a fallback when the clipboard cannot be written to.
    /// Keep in sync with the Escape-SendKeys function in launcher.ps1.
    /// </summary>
    public static string Escape(string text)
    {
        var sb = new StringBuilder(text.Length + 16);
        foreach (var c in text)
        {
            switch (c)
            {
                case '+': sb.Append("{+}"); break;
                case '^': sb.Append("{^}"); break;
                case '%': sb.Append("{%}"); break;
                case '~': sb.Append("{~}"); break;
                case '(': sb.Append("{(}"); break;
                case ')': sb.Append("{)}"); break;
                case '{': sb.Append("{{}"); break;
                case '}': sb.Append("}}"); break;
                case '[': sb.Append("{[}"); break;
                case ']': sb.Append("{]}"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }
}
