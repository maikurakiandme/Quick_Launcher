using System;
using System.IO;

namespace QuickLauncher.Wpf.Services;

/// <summary>
/// Rules for the paths we are willing to hand to explorer.exe.
///
/// Keep in sync with launcher.ps1 (PowerShell entry point) - both must
/// accept and reject the same paths.
/// </summary>
public static class PathRules
{
    /// <summary>
    /// Network (UNC) paths are rejected. Opening \\host\share makes Windows
    /// authenticate against that host, so a config coming from an untrusted
    /// source could leak NTLM credentials. They are also slow enough to make
    /// the launcher time out.
    /// </summary>
    public static bool IsNetworkPath(string path) =>
        path.StartsWith(@"\\", StringComparison.Ordinal) ||
        path.StartsWith("//", StringComparison.Ordinal);

    /// <summary>Paths must be rooted - relative paths depend on the current directory.</summary>
    public static bool IsUsablePath(string path)
    {
        if (string.IsNullOrWhiteSpace(path)) return false;
        if (IsNetworkPath(path)) return false;
        return Path.IsPathRooted(path);
    }
}
