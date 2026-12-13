# Quick Launcher

Open several folders as **tabs in a single Windows Explorer window** - one click, no more five separate windows.

[中文文档](README.zh-CN.md) · [Releases (download)](https://github.com/maikurakiandme/Quick_Launcher/releases) · [Report an issue](https://github.com/maikurakiandme/Quick_Launcher/issues)

![license](https://img.shields.io/badge/license-MIT-green) ![platform](https://img.shields.io/badge/platform-Windows%2011-blue) ![dotnet](https://img.shields.io/badge/.NET-10.0-512BD4)

<!-- SCREENSHOT
Put the images in docs/ (see docs/README.md), then uncomment the two lines below.

![Quick Launcher](docs/screenshot.png)
![Folders as tabs](docs/screenshot-tabs.png)
-->

## Features

- **One window, N tabs** - your folders open side by side in Explorer's tab bar
- **Folder groups** - keep a "work" set and a "daily" set, switch with one click
- **Two entry points** - a WPF app (GUI) or a pure PowerShell script, pick either
- **Zero dependencies** - no browser extension, no third-party software
- **Offline** - no network access, no telemetry, no analytics

## Requirements

- **Windows 11 22H2 or newer** for the tab experience. Windows 10 Explorer has
  no tab bar, so the app degrades to opening separate windows there.
- For the WPF app: [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)
  (or the SDK, if you build from source)
- For the PowerShell entry point: nothing - Windows ships PowerShell 5.1

## Quick start

### Option A - download the exe (recommended)

1. Grab `QuickLauncher.exe` from the [Releases page](https://github.com/maikurakiandme/Quick_Launcher/releases)
   - it is a single self-contained file, **no .NET installation required**
2. Put it anywhere (e.g. `C:\Tools\`) and run it
3. Click **Add** to pick your folders, then **Launch**

### Option B - build from source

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

### Option C - PowerShell only (no .NET)

Clone the repository and double-click **run.bat**. It reads the same config file.

## Configuration

| File | In git? | Purpose |
|---|---|---|
| `folders.example.json` | yes | Template with placeholder paths - the starting point |
| `folders.json` | **no** (git-ignored) | **Your** configuration |

Copy the template and edit it. If `folders.json` is missing, the app falls back
to the template - nothing breaks, the placeholder paths are simply skipped.

### Format (v3 - multiple groups)

```json
{
  "groups": [
    {
      "name": "Default",
      "folders": [
        { "path": "C:\\Users\\You\\Desktop" },
        { "path": "C:\\Users\\You\\Documents" }
      ]
    },
    {
      "name": "Work",
      "folders": [
        { "path": "D:\\Work" },
        { "path": "D:\\Project" }
      ]
    }
  ],
  "activeGroup": "Default"
}
```

- Field names must be **lowercase** (`groups` / `activeGroup` / `name` / `folders`)
- `activeGroup` selects the group the launcher opens
- Folder entries may also be plain strings (`"C:\\path"`); both shapes are read
- The older single-group format `{ "folders": [...] }` still works
- **Network paths (`\\server\share`) are refused on purpose** - see
  [Security](#security--privacy)

## How it works

The launcher starts `explorer.exe` on the first folder, then uses Win32 +
clipboard + `SendKeys` to add the remaining folders as tabs:

1. `EnumWindows` finds the Explorer window (`CabinetWClass`) **that this launch created**
2. `Ctrl+T` opens a new tab
3. `Ctrl+L` focuses the address bar
4. the path is pasted from the clipboard (this avoids the Chinese IME turning
   `\` into `,`)
5. `Enter` navigates

The clipboard is captured in full beforehand and restored afterwards - your
copied files and images survive a launch.

## Security & privacy

Quick Launcher runs entirely on your machine.

- **No network calls, no telemetry, no analytics, no update check.**
- Your folder list stays in `folders.json` next to the app.
- The clipboard is read and restored locally; it is never sent anywhere.
- Logs (`quicklauncher.log` / `launcher.log`) stay in the app folder.
- Network paths are refused: opening `\\host\share` makes Windows authenticate
  against that host, which can leak credentials.
- The config is written atomically; the previous version is kept as
  `folders.json.bak`.
- The PowerShell entry point uses your machine's execution policy and only falls
  back to `Bypass` when the script was blocked from starting.

See [SECURITY.md](SECURITY.md) for the full picture.

## Troubleshooting

| Symptom | Fix |
|---|---|
| Tabs open in the wrong Explorer window | Close other Explorer windows first, or click the target window once and press `Ctrl+T` manually |
| Path shows `、` instead of `\` | Switch to an English input method and try again |
| A folder does not open | Check the path; missing folders are skipped and logged as `[MISS]` |
| "Load failed" in the status bar | The config file is not valid JSON - open it and fix the syntax |
| Which file is being used? | The path is shown at the bottom of the app window |
| Nothing happens at all | Check `quicklauncher.log` / `launcher.log` for `[ERROR]` lines |

More cases are collected in [AGENTS.md](AGENTS.md).

## Development

```bash
dotnet build QuickLauncher.sln
dotnet test QuickLauncher.Tests/QuickLauncher.Tests.csproj
```

CI runs on every push; tagging `v*` publishes a single-file build to Releases.

See [CONTRIBUTING.md](CONTRIBUTING.md) before opening a pull request.

## License

[MIT](LICENSE)
