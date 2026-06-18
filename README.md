# Quick Launcher

一键打开 Windows 资源管理器，自动以 Tab 形式展示预设的多个文件夹。

## 快速开始

### 方式一（推荐）：WPF 图形界面

1. 用 VS Code 打开这个目录，按 **F5** 启动调试
2. 窗口里点 **Add** 加文件夹，**Up/Down** 调顺序，**Launch** 一键启动
3. 改完点 **Save** 写回 `folders.json`

或者直接跑：[QuickLauncher.Wpf/bin/Debug/net8.0-windows/QuickLauncher.exe](QuickLauncher.Wpf/bin/Debug/net8.0-windows/QuickLauncher.exe)

### 方式二：PowerShell 脚本（参考实现）

双击 [run.bat](run.bat)。

## 配置

`folders.json` 里的 `folders` 数组是预设列表。第一个是入口窗口的初始路径，后续每个作为新 Tab。

```json
{
  "folders": [
    "C:\\Users\\YourName\\Desktop",
    "C:\\Users\\YourName\\Documents",
    "D:\\Work"
  ]
}
```

## 工作原理

启动 `explorer.exe` 打开第一个路径，然后用 Win32 API + 剪贴板 + SendKeys 模拟键盘操作，依次把其他路径加成 Tab。

关键技术点：
- `EnumWindows` 找资源管理器窗口（`CabinetWClass`）
- `Ctrl+T` 开新 Tab
- `Ctrl+L` 把焦点切到地址栏
- 剪贴板粘贴路径（绕过中文输入法对 `\` 的拦截）
- `Enter` 跳转到路径

## 故障排查

| 症状 | 修法 |
|---|---|
| WPF 编译错 `Application` / `Clipboard` 歧义 | 这是 WPF + WinForms 混用已知问题，看 CLAUDE.md "WPF + WinForms 混用的歧义陷阱" |
| 弹窗一闪而过 | 双击 `run.bat` 而不是 `launcher.ps1` |
| 开了多个独立窗口 | 重新跑一次（explorer 已常驻会快） |
| 路径里 `\` 变 `、` | 临时切英文输入法，或再跑一次 |
| 某个路径没开 | 检查路径是否正确；不存在会跳过 |

详细的项目规范看 [CLAUDE.md](CLAUDE.md)。
