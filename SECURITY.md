# Security Policy

## What this app does with your data

Quick Launcher is a local, offline tool. It has **no network access, no telemetry,
no analytics and no update check**. Everything it touches stays on your machine:

| Data | Where it goes |
|---|---|
| Your folder list | `folders.json` next to the app - never uploaded |
| Your clipboard | Read and restored locally; the app pastes a path into Explorer's address bar and puts your original clipboard content back |
| Logs | `quicklauncher.log` / `launcher.log` in the app folder - local only |

## Reporting a vulnerability

If you find a security problem, please report it privately:

- Open a [security advisory](https://github.com/maikurakiandme/Quick_Launcher/security/advisories/new) on this repository, or
- open a regular issue asking for a private contact method.

Please do not open a public issue for an unfixed vulnerability. Expect a reply
within a few days.

## Hardening already in place

- **Network paths (`\\server\share`) are refused** - opening them makes Windows
  authenticate against a remote host, which can leak credentials.
- **The clipboard is restored in full** - every format is captured before the
  app touches it, so copied files and images are not lost.
- **The config file is written atomically** and the previous version is kept
  as `folders.json.bak`, so a crash cannot corrupt it.
- **`explorer.exe` is invoked by absolute path**, never resolved through `PATH`.
- **The PowerShell entry point does not silently bypass the execution policy**:
  it uses the machine policy and only falls back to `Bypass` when the script
  was blocked from starting.
