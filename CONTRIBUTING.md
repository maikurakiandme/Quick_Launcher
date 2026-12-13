# Contributing

Thanks for helping out. This is a small, focused tool - contributions that keep
it small and reliable are the most valuable ones.

## Ground rules

1. **Read [AGENTS.md](AGENTS.md) first.** It is the project spec: directory
   layout, technical constraints and the troubleshooting log.
2. **The PowerShell entry point and the C# app must stay in sync.** Both read the
   same config schema and must accept the same paths. If you change one, change
   the other in the same commit.
3. **Do not touch the send-keys sequence** (`Ctrl+T` -> `Ctrl+L` -> paste ->
   `Enter`). It works around the Chinese IME swallowing `\` characters.

## Development

```bash
git clone https://github.com/maikurakiandme/Quick_Launcher.git
cd Quick_Launcher
dotnet build QuickLauncher.sln
dotnet test QuickLauncher.Tests/QuickLauncher.Tests.csproj
```

- Visual Studio: open `QuickLauncher.sln`, press **F5**.
- VS Code: open the folder, press **F5** (a build task is configured).

Requirements: Windows 10/11 and the .NET 10 SDK (`global.json` pins the
minimum version).

## Before you open a pull request

```bash
dotnet build QuickLauncher.sln --configuration Release   # must be warning-free
dotnet test QuickLauncher.Tests/QuickLauncher.Tests.csproj
```

CI runs the same two commands on every push, plus a syntax check of
`launcher.ps1`.

## Commits and pull requests

- One topic per commit, message in the imperative mood (`fix: ...`, `feat: ...`).
- Describe *why* in the PR body, not *what* - the diff already shows what.
- If you change behaviour, update `AGENTS.md` and `README.md` in the same PR.

## Adding a feature

1. Add a line to the "可能的扩展" section at the bottom of `AGENTS.md` first.
2. Implement it.
3. Add tests if it touches config parsing or the clipboard.
4. Update the docs.

## Reporting bugs

Use the issue template and include your Windows version plus the log file
(`quicklauncher.log` or `launcher.log`). Please remove your personal folder
paths from anything you attach.
