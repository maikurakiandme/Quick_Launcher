# Quick Launcher

Open several folders as **tabs in a single Windows Explorer window** - one click, no more five separate windows.

[中文文档](README.zh-CN.md) · [Releases (download)](https://github.com/maikurakiandme/Quick_Launcher/releases) · [Report an issue](https://github.com/maikurakiandme/Quick_Launcher/issues)

![license](https://img.shields.io/badge/license-MIT-green) ![platform](https://img.shields.io/badge/platform-Windows%2011-blue) ![dotnet](https://img.shields.io/badge/.NET-10.0-512BD4)

![Quick Launcher](docs/screenshot.png)
![Folders as tabs](docs/screenshot-tabs.png)

## Features

- **One window, N tabs** - your folders open side by side in Explorer's tab bar
- **Folder groups** - keep a "work" set and a "daily" set, switch with one click
- **One-click updates** - the app checks for a new release, verifies it and upgrades silently
- **Windows 11 Fluent look** - rounded corners, light/dark theme, follows the system
- **Two entry points** - a WPF app (GUI) or a pure PowerShell script, pick either
- **Zero dependencies** - no browser extension, no third-party software

## Requirements

- **Windows 11 22H2 or newer** for the tab experience. Windows 10 Explorer has
  no tab bar, so the app degrades to opening separate windows there.
- The installed version needs the **.NET 10 Desktop Runtime** (about 30 MB):
  already installed -> nothing to do; missing -> the setup bootstrapper offers
  to download it from Microsoft's CDN
- The portable exe is self-contained, so **no .NET installation required**
- Building from source needs the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- For the PowerShell entry point: nothing - Windows ships PowerShell 5.1

## Quick start

### Option A - install (recommended)

1. Grab `QuickLauncher-Setup-<version>.exe` (about 0.6 MB) from the
   [Releases page](https://github.com/maikurakiandme/Quick_Launcher/releases)
2. Double-click to install (no administrator rights needed); a "Quick Launcher"
   shortcut appears in the Start menu.
   If the .NET 10 Desktop Runtime is missing, the installer offers to download it
   (about 30 MB from Microsoft's CDN). Machines that already have it skip this step.
3. In the app, click **添加** (Add) to pick folders and **启动** (Launch) to open
   them as tabs

There is also `QuickLauncher-Setup-<version>.msi` (same app, same installer
behaviour) if you prefer `msiexec` for unattended deployment.

Install location: `%LOCALAPPDATA%\Programs\QuickLauncher`.
To uninstall: Settings -> Apps -> Installed apps -> Quick Launcher.

### Option B - portable exe (no installation)

Download `QuickLauncher.exe` - a single self-contained file (about 60 MB),
**no .NET required**.
Put it anywhere (e.g. `C:\Tools\`) and run it. The config and the log live next
to the exe.

### Option C - build from source

```bash
git clone https://github.com/maikurakiandme/Quick_Launcher.git
cd Quick_Launcher
copy folders.example.json folders.json   # Windows CMD; PowerShell: Copy-Item
```

Edit `folders.json` with your own paths, then:

```bash
dotnet build QuickLauncher.sln
dotnet run --project QuickLauncher.Wpf/QuickLauncher.Wpf.csproj
```

Visual Studio: open `QuickLauncher.sln`, press **F5**. VS Code: open the folder, press **F5**.

### Option D - PowerShell only (no .NET)

Clone the repository and double-click **run.bat**. It reads the same config file.

## The interface

The UI is **Chinese**, built on the Windows 11 Fluent design language.

- **Groups** - switch between "默认 / 工作 / ..." in the dropdown at the top left;
  each group keeps its own folder list. The built-in **默认** group cannot be renamed.
- **Toolbar** - add, remove, move up, move down, save
- **List gestures** - **drag** an entry to reorder it (an accent line shows where
  it will land), **double-click** an entry to pick a different folder
- **启动** (Launch) - opens every folder of the current group as Explorer tabs
  (the same path can be added more than once - it opens as several identical tabs)
- **设置** (Settings, gear icon next to the group dropdown):
  - Appearance: follow the system / light / dark
  - Startup: launch the last group on startup, check for updates on startup,
    **quit the app once the tabs are open**
  - About: version, check for updates, open the releases page
- **Status toasts** - save / add / launch feedback shows up as a floating toast in
  the bottom left of the list and fades away after a few seconds

## Updates

- **In-app**: Settings -> About -> 检查更新 (Check for updates).
- **The installed version updates incrementally**: only the app's own files are
  downloaded (**~0.3 MB**), verified against the published SHA256, then swapped
  in and the app restarts.
- **The portable build is a single file** and therefore cannot update
  incrementally - it replaces the whole exe (~60 MB).
- Only "check for updates" touches the network, and it only calls `api.github.com`.
  **Nothing about your machine is uploaded.**

## Configuration

| File | In the repo? | Purpose |
|---|---|---|
| `folders.example.json` | yes | Template using `%USERPROFILE%` placeholders |
| `folders.json` | **no** (git ignored) | **Your** folder configuration |
| `settings.json` | **no** (git ignored) | Theme and app settings |

No `folders.json`? The app creates a **默认** group for you from the folders that
really exist on your machine (Desktop / Documents / Downloads) - no dead
placeholder paths. The template's `%USERPROFILE%` variables are expanded at load
time, so it also just works out of the box.

### Format (v3, multiple groups)

```json
{
  "groups": [
    {
      "name": "默认",
      "folders": [
        { "path": "C:\\Users\\you\\Desktop" },
        { "path": "C:\\Users\\you\\Documents" }
      ]
    },
    {
      "name": "工作",
      "folders": [
        { "path": "D:\\Work" },
        { "path": "D:\\Project" }
      ]
    }
  ],
  "activeGroup": "默认"
}
```

- All field names must be **lowercase** (`groups` / `activeGroup` / `name` / `folders`)
- `activeGroup` decides which group opens on startup
- `folders` also accepts plain strings (`"C:\\path"`)
- The old single-group format `{ "folders": [...] }` still works
- **UNC paths (`\\server\share`) are refused on purpose** - see [Security](#security--privacy)

### Settings (settings.json)

```json
{
  "theme": "System",
  "autoLaunchOnStartup": false,
  "checkUpdateOnStartup": false,
  "autoExitAfterLaunch": false
}
```

- `theme`: `System` (follow the system), `Light` or `Dark`
- `autoLaunchOnStartup`: open the last group as soon as the app starts
- `checkUpdateOnStartup`: check for updates on startup (off by default)
- `autoExitAfterLaunch`: quit the app once every tab has been opened (off by
  default). The app only quits when the Explorer window really opened - a failed
  or cancelled launch keeps the window on screen.

## How it works

The app lets `explorer.exe` open the first folder, then uses Win32 + the clipboard
+ synthesized keystrokes (`SendInput`) to turn the rest into tabs:

1. `EnumWindows` finds the **newly created** Explorer window (`CabinetWClass`)
2. `Ctrl+T` opens a new tab
3. `Ctrl+L` focuses the address bar
4. The path is pasted from the clipboard (this dodges Chinese IME turning `\` into `,`)
5. `Enter` navigates

Every step waits for the real window / tab state instead of sleeping on a fixed
timer, so a whole group opens in a few seconds. If a tab does not navigate, the
app opens a fresh tab and retries instead of poking the broken one.

The clipboard is captured in full before and restored afterwards - your copied files
and images are not lost.

## Security & privacy

Quick Launcher runs entirely on your machine.

- **Nothing is uploaded. No telemetry, no analytics.**
- Only "check for updates" uses the network, and it only talks to `api.github.com`
  (the public Releases endpoint). The request contains no local paths, no folder
  list and no identifier.
- Your folder list stays in `folders.json` next to the app.
- The clipboard is read and restored locally; it never leaves the machine.
- Logs (`quicklauncher.log` / `launcher.log`) stay in the app folder.
- UNC paths are refused: opening `\\host\share` makes Windows authenticate against
  that host, which can leak credentials.
- The config is written atomically, the previous version is kept as `folders.json.bak`.
- The PowerShell entry point uses the machine execution policy and only falls back
  to `Bypass` when the script did not start at all.

See [SECURITY.md](SECURITY.md) for the full picture.

## Troubleshooting

| Symptom | Fix |
|---|---|
| Tabs open in the wrong Explorer window | Close other Explorer windows first, or click the target window before `Ctrl+T` |
| `\` shows up as `、` | Switch to an English IME and try again |
| One folder did not open | Check the path; missing ones are skipped and logged as `[MISS]` |
| A toast says "读取失败" | The config is not valid JSON - open it and fix the syntax |
| Which file is actually used? | By default `folders.json` next to the exe - see AGENTS.md |
| Nothing happens at all | Look for `[ERROR]` lines in `quicklauncher.log` / `launcher.log` |
| Update check fails | No network or GitHub rate limit - download manually from the releases page |

More cases in [AGENTS.md](AGENTS.md).

## Development

```bash
dotnet build QuickLauncher.sln
dotnet test QuickLauncher.Tests/QuickLauncher.Tests.csproj
```

Every push runs CI; tagging `v*` publishes the setup bootstrapper, the MSI, the
incremental update package and the portable build to Releases.

Please read [CONTRIBUTING.md](CONTRIBUTING.md) before opening a PR.

## License

[MIT](LICENSE)
