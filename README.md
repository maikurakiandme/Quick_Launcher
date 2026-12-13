# Quick Launcher

一键打开 Windows 资源管理器，自动以 Tab 形式展示预设的多个文件夹。支持**多标签组**（v3.0）：预设几组文件夹，启动时选一个就开一组 Tab。

![license](https://img.shields.io/badge/license-MIT-green) ![platform](https://img.shields.io/badge/platform-Windows%2010%2F11-blue)

## 特点

- **一个窗口 + N 个 Tab**，不再开一堆独立窗口
- **多标签组**：工作用一组、日常用一组，切换即用
- 两种入口：WPF 图形界面（推荐）/ 纯 PowerShell 脚本
- 零第三方依赖，不装任何浏览器插件

## 环境要求

- Windows 10 / 11
- WPF 界面需要 [.NET 8 桌面运行时](https://dotnet.microsoft.com/download/dotnet/8.0)（或 SDK）
- PowerShell 方式只需要 Windows 自带的 PowerShell 5.1

## 快速开始

### 方式一（推荐）：WPF 图形界面

1. 克隆仓库后先准备自己的配置（见下方「配置」）：
   ```bash
   copy folders.example.json folders.json   # Windows CMD；PowerShell 用 Copy-Item
   ```
   然后把 `folders.json` 里的占位路径改成你自己的
2. 编译：

   ```bash
   dotnet build QuickLauncher.Wpf/QuickLauncher.Wpf.csproj
   ```

3. 运行 `QuickLauncher.Wpf/bin/Debug/net8.0-windows/QuickLauncher.exe`
   （用 VS Code 打开本目录可直接按 **F5** 启动调试）

4. 界面操作：
   - 顶部 **Group 下拉框**选当前活动组；点 **New / Rename / Delete** 管理组
   - 下方 DataGrid 显示当前组的文件夹：点 **Add** 加、**Remove** 删、**Up/Down** 调顺序
   - 点 **Save** 写回 `folders.json`
   - 点 **Launch** 一键启动（当前活动组的所有文件夹开成 Tab）

> 想发一个免安装的单文件 exe，见文末「发布」。

### 方式二：PowerShell 脚本（参考实现）

双击 [run.bat](run.bat)。脚本会读 v3 schema 的 `activeGroup` 字段启动那一组，不需要 .NET。

## 配置

仓库里有两个文件：

| 文件 | 是否入库 | 说明 |
|---|---|---|
| `folders.example.json` | ✅ 入库 | 模板，含占位路径，新克隆的起点 |
| `folders.json` | ❌ git 忽略 | **你自己的**配置，路径填这里 |

新克隆后先 `copy folders.example.json folders.json` 再改路径。找不到 `folders.json` 时程序会回退读模板（路径不存在会被跳过），不会报错。

`folders.json`——v3 格式（多组）：

```json
{
  "groups": [
    { "name": "默认", "folders": [{ "path": "C:\\path1" }, { "path": "C:\\path2" }] },
    { "name": "工作", "folders": [{ "path": "D:\\Work" }, { "path": "D:\\Project" }] }
  ],
  "activeGroup": "默认"
}
```

- `activeGroup` 是当前活动组的名字（v1.0 PS 启动时按这个名字找）
- **v3 里 `folders` 是对象数组**（`{"path": "..."}`，WPF Save 写出的就是这个格式）；v2 的纯字符串数组也能读
- 字段名必须小写（`groups` / `activeGroup` / `name` / `folders`）—— 改后会导致读不到
- **兼容 v2 旧格式** `{ "folders": [...] }` —— WPF 启动时自动包装为 "默认" 组
- **路径不存在会被跳过**（控制台显示 `[MISS]`）
- 不建议用网络盘 UNC 路径（`\\server\share`）：启动慢，容易超时

## 工作原理

启动 `explorer.exe` 打开第一个路径，然后用 Win32 API + 剪贴板 + SendKeys 模拟键盘操作，依次把其他路径加成 Tab。

关键技术点：
- `EnumWindows` 找资源管理器窗口（`CabinetWClass`）
- `Ctrl+T` 开新 Tab
- `Ctrl+L` 把焦点切到地址栏
- 剪贴板粘贴路径（绕过中文输入法对 `\` 的拦截）
- `Enter` 跳转到路径

## 发布

框架依赖（~150KB，需 .NET 8 桌面运行时）：

```bash
dotnet publish QuickLauncher.Wpf/QuickLauncher.Wpf.csproj -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true
```

自包含（~70MB，无运行时依赖）：把 `--self-contained false` 改成 `true`，并加 `-p:EnableCompressionInSingleFile=true`。

## 故障排查

| 症状 | 修法 |
|---|---|
| WPF 启动后 ComboBox 显示 "默认" 但 DataGrid 空、状态栏 "Loaded 1 group(s), active: 默认 (0 folders)" | `FolderGroup.Folders` 必须是 public setter（`{ get; set; }`），不能用 init-only getter——`System.Text.Json` 在 `PropertyNameCaseInsensitive` 模式下对 init-only 集合返回 0 items。完整根因看 AGENTS.md "System.Text.Json 已知陷阱" |
| WPF 启动后 ComboBox / DataGrid 全空，状态栏 "Empty or invalid folders.json" | 这是 v3 schema 字段名大小写问题（看 AGENTS.md "故障排查"对应行） |
| 改了根目录 `folders.json`，但 Debug / Release / publish 启动看到的还是旧内容 | `MainViewModel.ConfigPath` 现在 BaseDirectory 优先、BaseDirectory 缺失时向上找项目根——所以删掉 `bin/.../folders.json` 让向上找生效 |
| WPF 编译错 `Application` / `Clipboard` 歧义 | WPF + WinForms 混用已知问题，看 AGENTS.md "WPF + WinForms 混用的歧义陷阱" |
| 弹窗一闪而过 | 双击 `run.bat` 而不是 `launcher.ps1` |
| 开了多个独立窗口 | 重新跑一次（explorer 已常驻会快） |
| 路径里 `\` 变 `、` | 临时切英文输入法，或再跑一次 |
| 某个路径没开 | 检查路径是否正确；不存在会跳过 |

## 贡献

欢迎提 Issue 和 PR。项目规范（目录约定、技术约束、故障排查沉淀）见 [AGENTS.md](AGENTS.md)。

## License

[MIT](LICENSE)
