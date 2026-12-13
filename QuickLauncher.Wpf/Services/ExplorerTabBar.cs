using System;
using System.Windows.Automation;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// Reads the number of tabs in an Explorer window through UI Automation.
///
/// This is what makes the launcher reliable: a freshly created Explorer window
/// needs a moment before its tab bar exists, and a Ctrl+T sent too early is
/// silently swallowed (the folder is then pasted into the current tab instead
/// of a new one). Counting the tabs lets us wait for readiness and verify
/// that every Ctrl+T actually did something.
/// </summary>
public static class ExplorerTabBar
{
    /// <summary>Class name of the Explorer tab strip (XAML TabView).</summary>
    private const string TabViewClassName = "Microsoft.UI.Xaml.Controls.TabView";

    /// <summary>Class name of a single tab inside the strip.</summary>
    private const string TabItemClassName = "ListViewItem";

    /// <summary>Tab count could not be determined (UI Automation failed).</summary>
    public const int Unknown = -1;

    /// <summary>This Explorer window has no tab bar (Windows 10, or tabs disabled).</summary>
    public const int NoTabBar = -2;

    /// <summary>Number of tabs in the window, or one of the constants above.</summary>
    public static int CountTabs(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return Unknown;

        try
        {
            var root = AutomationElement.FromHandle(hwnd);
            if (root is null) return Unknown;

            var tabView = root.FindFirst(
                TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ClassNameProperty, TabViewClassName));

            if (tabView is null)
            {
                // No tab strip. Fall back to counting tab-strip items only
                // (the ribbon also exposes TabItem elements, so filter them).
                var items = root.FindAll(
                    TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
                int ribbonAware = 0;
                foreach (AutomationElement item in items)
                {
                    if (item.Current.ClassName == TabItemClassName) ribbonAware++;
                }
                return ribbonAware > 0 ? ribbonAware : NoTabBar;
            }

            var tabs = tabView.FindAll(
                TreeScope.Descendants,
                new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.TabItem));
            return tabs.Count;
        }
        catch
        {
            return Unknown;
        }
    }
}
