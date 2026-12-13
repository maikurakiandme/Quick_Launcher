# Quick Launcher

把多个文件夹**开成同一个资源管理器窗口里的标签页**——一次点击，不用再开五个独立窗口。

[English](README.md) · [Releases（下载）](https://github.com/maikurakiandme/Quick_Launcher/releases) · [反馈问题](https://github.com/maikurakiandme/Quick_Launcher/issues)

![license](https://img.shields.io/badge/license-MIT-green) ![platform](https://img.shields.io/badge/platform-Windows%2011-blue) ![dotnet](https://img.shields.io/badge/.NET-10.0-512BD4)

<!-- 截图
把图片放到 docs/ 目录（见 docs/README.md），然后取消下面几行的注释。

![Quick Launcher](docs/screenshot.png)
![多标签效果](docs/screenshot-tabs.png)
-->

## 特性

- **一个窗口，N 个标签**——文件夹并排放在资源管理器的标签栏里
- **文件夹分组**——「工作」一套、「日常」一套，点一下就切换
- **两种入口**——WPF 图形界面（推荐）或纯 PowerShell 脚本，任选
- **零第三方依赖**——不装浏览器插件，不装任何外部软件
- **完全离线**——不联网、无遥测、无统计

## 环境要求

- **Windows 11 22H2 及以上**才有标签页。Windows 10 的资源管理器没有标签栏，
  此时应用会退化成「开多个独立窗口」
- WPF 界面需要 [.NET 10 桌面运行时](https://dotnet.microsoft.com/download/dotnet/10.0)
  （从源码编译则需要 SDK）
- PowerShell 方式不需要任何额外安装（Windows 自带 PowerShell 5.1）

## 快速开始

### 方式 A：下载 exe（推荐）

1. 到 [Releases 页面](https://github.com/maikurakiandme/Quick_Launcher/releases) 下载
   `QuickLauncher.exe`——单文件自包含，**不需要装 .NET**
2. 放到任意目录（比如 `C:\Tools\`），双击运行
3. 点 **Add** 选文件夹，点 **Launch** 启动

### 方式 B：从源码运行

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

### 方式 C：只用 PowerShell（不需要 .NET）

克隆仓库后双击 **run.bat**，它读的是同一份配置文件。

## 配置

| 文件 | 是否入库 | 用途 |
|---|---|---|
| `folders.example.json` | 是 | 带占位路径的模板，新手起点 |
| `folders.json` | **否**（git 忽略） | **你自己的**配置 |

把模板复制一份再改。没有 `folders.json` 时程序会自动回退读模板，不会出错，
只是占位路径会被跳过。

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

## 工作原理

先让 `explorer.exe` 打开第一个文件夹，再用 Win32 + 剪贴板 + `SendKeys` 把其余
文件夹加成标签：

1. `EnumWindows` 找到**本次启动新建的**资源管理器窗口（`CabinetWClass`）
2. `Ctrl+T` 开新标签
3. `Ctrl+L` 聚焦地址栏
4. 从剪贴板粘贴路径（绕开中文输入法把 `\` 变成 `,` 的问题）
5. `Enter` 跳转

剪贴板在粘贴前会被完整快照、之后原样恢复——你复制的文件和图片不会丢。

## 安全与隐私

Quick Launcher 全程只在本机运行。

- **不联网、无遥测、无统计、无更新检查。**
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
| 状态栏显示 "Load failed" | 配置文件不是合法 JSON，打开检查语法 |
| 想知道到底在用哪个文件 | 程序窗口底部会显示完整路径 |
| 完全没反应 | 看 `quicklauncher.log` / `launcher.log` 里的 `[ERROR]` |

更多案例见 [AGENTS.md](AGENTS.md)。

## 开发

```bash
dotnet build QuickLauncher.sln
dotnet test QuickLauncher.Tests/QuickLauncher.Tests.csproj
```

每次推送都会跑 CI；打 `v*` 标签会自动发布单文件版本到 Releases。

提 PR 前请先看 [CONTRIBUTING.md](CONTRIBUTING.md)。

## 许可证

[MIT](LICENSE)
