using System.Windows.Forms;

namespace QuickLauncher.Wpf.Services;

public static class SendKeysService
{
    public static void Send(string keys) => SendKeys.SendWait(keys);
    public static void CtrlT() => Send("^t");
    public static void CtrlL() => Send("^l");
    public static void CtrlV() => Send("^v");
    public static void Enter() => Send("{ENTER}");
}
