# Quick Launcher

把多个文件夹**开成同一个资源管理器窗口里的标签页**——一次点击，不用再开五个独立窗口。

[English](README.md) · [Releases（下载）](https://github.com/maikurakiandme/Quick_Launcher/releases) · [反馈问题](https://github.com/maikurakiandme/Quick_Launcher/issues)

![license](https://img.shields.io/badge/license-MIT-green) ![platform](https://img.shields.io/badge/platform-Windows%2011-blue) ![dotnet](https://img.shields.io/badge/.NET-10.0-512BD4)

![Quick Launcher](docs/screenshot.png)
![Folders as tabs](docs/screenshot-tabs.png)

## 特性

- **一个窗口，N 个标签**——文件夹并排放在资源管理器的标签栏里
- **文件夹分组**——「工作」一套、「日常」一套，点一下就切换
- **一键升级**——应用内「检查更新」，下载新安装包、校验后静默升级
- **Windows 11 Fluent 风格**——圆角、浅色/深色主题、跟随系统
- **两种入口**——WPF 图形界面（推荐）或纯 PowerShell 脚本，任选
- **零第三方依赖**——不装浏览器插件，不装任何外部软件

## 环境要求

- **Windows 11 22H2 及以上**才有标签页。Windows 10 的资源管理器没有标签栏，
  此时应用会退化成「开多个独立窗口」
- **安装版需要 .NET 10 Desktop Runtime**（约 30MB）：
  装过就直接用；没装过，安装引导器会提示你下载
- **便携版自包含**，不需要装 .NET
- 从源码运行需要 [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0)
- PowerShell 方式不需要任何额外安装（Windows 自带 PowerShell 5.1）

## 快速开始

### 方式 A：装安装包（推荐）

1. 到 [Releases 页面](https://github.com/maikurakiandme/Quick_Launcher/releases) 下载
   `QuickLauncher-Setup-版本号.exe`（约 0.6MB）
2. 双击安装（不需要管理员权限）；缺 .NET 10 时会提示下载，装过就直接开始
3. 开始菜单会出现「Quick Launcher」，在应用里点 **添加** 选文件夹，点 **启动** 就能开成一排标签

安装位置：`%LOCALAPPDATA%\Programs\QuickLauncher`。
要卸载：设置 → 应用 → 已安装的应用 → 找到 Quick Launcher。

另有单独的 `QuickLauncher-Setup-版本号.msi`（同样约 0.6MB），
给想用 `msiexec` 静默部署的人用。

### 方式 B：便携版（不装也能用）

下载 `QuickLauncher.exe`——单文件自包含（约 60MB），**不需要装 .NET**，
放到任意目录（比如 `C:\Tools\`）双击运行。配置和日志就在 exe 旁边。

### 方式 C：从源码运行

```bash
git clone https://github.com/maikurakiandme/Quick_Launcher.git
cd Quick_Launcher
copy folders.example.json folders.json   # Windows CMD；PowerShell 用 Copy-Item
```

把 `folders.json` 里的占位路径改成你自己的，然后：

```bash
dotnet build QuickLauncher.sln
dotnet run --project QuickLauncher.Wpf/QuickLauncher.Wpf.csproj
```

Visual Studio：打开 `QuickLauncher.sln` 按 **F5**。VS Code：打开目录按 **F5**。

### 方式 D：只用 PowerShell（不需要 .NET）

克隆仓库后双击 **run.bat**，它读的是同一份配置文件。

## 界面

- **分组**：顶部「分组」下拉框切换「默认 / 工作 / 自定义」等分组，各自保存一套文件夹
  （内置的「默认」分组不允许重命名）
- **工具栏**：添加、移除、上移、下移、保存
- **列表交互**：按住条目**拖动**可调整顺序（拖动时有插入位置指示线），
  **双击**条目可重新选一个文件夹路径
- **启动**：一次把当前分组的全部文件夹开成资源管理器的标签
  （同一个路径可以重复添加，会开成多个一样的标签）
- **设置**（齿轮图标，在顶部「分组」下拉框右边）：
  - 外观：跟随系统 / 浅色 / 深色
  - 启动：启动时自动打开上次分组、启动时自动检查更新、**启动完成后自动退出程序**
  - 关于：版本号、检查更新、打开发布页
- **状态提示**：保存、增删文件夹、启动进度等反馈以浮层提示条的形式出现在列表左下角，几秒后自动消失

## 更新

- **应用内更新**：设置 → 关于 → 检查更新。
- **安装版走增量更新**：只下载 app 自己那几个文件（**约 0.3MB**），
  校验 SHA256 后覆盖文件并自动重启。
- **便携版是单文件 exe**，没法做增量更新，检查更新时会整包替换 exe（约 60MB）。
- 更新只访问 GitHub API 与发布附件，**不会上传任何本地信息**；
  只有手动点「检查更新」才会联网。

## 配置

| 文件 | 是否入库 | 用途 |
|---|---|---|
| `folders.example.json` | 是 | 用 `%USERPROFILE%` 占位的模板 |
| `folders.json` | **否**（git 忽略） | **你自己的**文件夹配置 |
| `settings.json` | **否**（git 忽略） | 主题等应用设置 |

没有 `folders.json` 时，程序会按你机器上**真实存在**的目录（桌面 / 文档 / 下载）
自动生成一个「默认」分组，不会再出现打不开的占位路径；
模板里的 `%USERPROFILE%` 也会在读取时自动展开，开箱即用。

### 格式（v3 多分组）

```json
{
  "groups": [
    {
      "name": "默认",
      "folders": [
        { "path": "C:\\Users\\你\\桌面" },
        { "path": "C:\\Users\\你\\文档" }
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

- 字段名必须**小写**（`groups` / `activeGroup` / `name` / `folders`）
- `activeGroup` 决定启动时打开哪一组
- `folders` 里也可以直接写字符串（`"C:\\path"`），两种写法都能读
- 旧的单组格式 `{ "folders": [...] }` 仍然兼容
- **网络路径（`\\server\share`）会被主动拒绝**——原因见[安全与隐私](#安全与隐私)

### 设置（settings.json）

```json
{
  "theme": "System",
  "autoLaunchOnStartup": false,
  "checkUpdateOnStartup": false,
  "autoExitAfterLaunch": false
}
```

- `theme`：`System`（跟随系统）/ `Light` / `Dark`
- `autoLaunchOnStartup`：启动应用后自动打开上次分组
- `checkUpdateOnStartup`：启动时自动检查更新（默认关闭）
- `autoExitAfterLaunch`：标签全部开好后自动退出程序（默认关闭）。
  **只有成功打开资源管理器窗口才会退出**；启动失败或被中止都会把窗口留着。

## 工作原理

先让 `explorer.exe` 打开第一个文件夹，再用 Win32 + 剪贴板 + `SendInput` 合成按键
把其余文件夹加成标签：

1. `EnumWindows` 找到**本次启动新建的**资源管理器窗口（`CabinetWClass`）
2. `Ctrl+T` 开新标签
3. `Ctrl+L` 聚焦地址栏
4. 从剪贴板粘贴路径（绕开中文输入法把 `\` 变成 `,` 的问题）
5. `Enter` 跳转

每一步都是等真实状态（窗口出现、标签就绪、导航完成）而不是固定延时，
所以一组文件夹几秒内就能开完；某个标签导航失败时会重开一个标签重试。
剪贴板在粘贴前会被完整快照、之后原样恢复——你复制的文件和图片不会丢。

## 安全与隐私

Quick Launcher 全程只在本机运行。

- **不上传任何数据、无遥测、无统计。**
- 只有「检查更新」会联网，访问的是 `api.github.com`（公开的 Releases 接口），
  请求里不含本机路径、文件夹列表或任何标识信息。
- 文件夹列表只存在程序目录下的 `folders.json` 里。
- 剪贴板只在本地读取与恢复，不会外传。
- 日志（`quicklauncher.log` / `launcher.log`）留在程序目录。
- 拒绝网络路径：打开 `\\host\share` 会让 Windows 向该主机发起认证，
  可能泄露凭据。
- 配置采用原子写入，上一版保留为 `folders.json.bak`。
- PowerShell 入口优先使用系统自身的执行策略，只有脚本根本没启动时才降级到
  `Bypass`。

完整说明见 [SECURITY.md](SECURITY.md)。

## 故障排查

| 症状 | 处理 |
|---|---|
| 标签开到了别的资源管理器窗口 | 先关掉其他资源管理器窗口；或手动点一下目标窗口再按 `Ctrl+T` |
| 路径里的 `\` 变成 `、` | 临时切英文输入法再试 |
| 某个文件夹没打开 | 检查路径；不存在的会被跳过，日志里显示 `[MISS]` |
| 提示条显示「读取失败」 | 配置文件不是合法 JSON，打开检查语法 |
| 想知道到底在用哪个文件 | 见 AGENTS.md「改配置」：默认是 exe 同目录的 `folders.json` |
| 完全没反应 | 看 `quicklauncher.log` / `launcher.log` 里的 `[ERROR]` |
| 检查更新失败 | 断网或 GitHub 限流，可手动去发布页下载 |

更多案例见 [AGENTS.md](AGENTS.md)。

## 开发

```bash
dotnet build QuickLauncher.sln
dotnet test QuickLauncher.Tests/QuickLauncher.Tests.csproj
```

每次推送都会跑 CI；打 `v*` 标签会自动发布安装引导器、MSI、增量包与便携版到 Releases。

提 PR 前请先看 [CONTRIBUTING.md](CONTRIBUTING.md)。

## 许可证

[MIT](LICENSE)
