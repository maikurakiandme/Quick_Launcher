# Security Policy

## What this app does with your data

Quick Launcher is a local tool. It has **no telemetry, no analytics and uploads
nothing**. Everything it touches stays on your machine:

| Data | Where it goes |
|---|---|
| Your folder list | `folders.json` next to the app - never uploaded |
| Your clipboard | Read and restored locally; the app pastes a path into Explorer's address bar and puts your original clipboard content back |
| Logs | `quicklauncher.log` / `launcher.log` in the app folder - local only |

## The only network access: update checks

Since v1.1.0 the app can check GitHub for a new release. That check:

- happens **only** when you click 检查更新 / "Check for updates" (or when you
  explicitly enable "check for updates on startup" in the settings);
- talks to exactly one endpoint: `https://api.github.com/repos/maikurakiandme/Quick_Launcher/releases/latest`;
- sends a normal HTTPS request with a `User-Agent` header - no local paths, no
  folder list, no machine identifier, no telemetry payload;
- downloads the published installer and **verifies its SHA256 against the digest
  published with the release** before running it.

No other code path performs network I/O. The PowerShell entry point never touches
the network either.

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
- **Update downloads are hash-verified** against the SHA256 digest published
  together with the release, and only then handed to `msiexec`.
- **The installer installs per user** (`%LOCALAPPDATA%\Programs\QuickLauncher`),
  so it never needs administrator rights.
- **`explorer.exe` is invoked by absolute path**, never resolved through `PATH`.
- **The PowerShell entry point does not silently bypass the execution policy**:
  it uses the machine policy and only falls back to `Bypass` when the script
  was blocked from starting.
