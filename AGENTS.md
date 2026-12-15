# Quick Launcher

一键打开 Windows 资源管理器，自动以 Tab 形式展示预设的多个文件夹。

## 这个项目是什么

- **目标**：双击 exe / run.bat，1 个 explorer 窗口 + N 个 Tab，每个 Tab 一个预设文件夹
- **用户**：自己用
- **形态**：
  - **WPF 入口**（推荐，v1.3.2）：[QuickLauncher.Wpf/bin/Debug/net10.0-windows/QuickLauncher.exe](QuickLauncher.Wpf/) — 图形界面，中文，多标签组管理（增/删/重命名/切换），设置面板，Windows 11 Fluent 风格
  - **安装包**（推荐给普通用户）：`QuickLauncher-Setup.exe` 安装引导器（内嵌 `installer/` 的 MSI），双击安装，免管理员权限，缺运行时时自动下载，支持应用内静默升级
  - **PowerShell 入口**（保留）：`run.bat` → `launcher.ps1` — 纯脚本，功能与 WPF 一致（1:1）
- **核心原理**：启动 explorer.exe 后用 Win32 + 剪贴板 + SendInput（`KeyboardInjector`）模拟 Ctrl+T / Ctrl+L / Ctrl+V，把多个路径加成 Tab

## 文件结构

```
Quick_Launcher/
├── folders.json            # 本地个人配置（v3 schema）——已 git 忽略，不入库
├── folders.example.json    # 配置模板（入库）：用 %USERPROFILE% 变量，读取时自动展开
├── settings.json           # 本地个人设置（主题等）——已 git 忽略，不入库
├── launcher.ps1            # v1.0 PowerShell 脚本（参考实现，不要删；已升级读 v3 schema）
├── run.bat                 # v1.0 入口：调 powershell 跑 launcher.ps1
├── Directory.Build.props   # 全仓库统一版本号（WPF 工程与 MSI 安装包共用）
├── global.json             # .NET SDK 版本钉死（10.0.100+）
├── QuickLauncher.sln       # 解决方案（WPF + 测试）
├── .github/                # CI / Release 工作流、Issue 模板
│   ├── workflows/ci.yml, release.yml
│   └── ISSUE_TEMPLATE/
├── .vscode/                # VS Code 工作区配置
│   ├── tasks.json
│   └── launch.json
├── QuickLauncher.Wpf/      # WPF 项目（net10.0-windows）
│   ├── QuickLauncher.Wpf.csproj
│   ├── app.manifest        # 声明 Win11 支持（圆角 / 深色标题栏依赖它）
│   ├── assets/icon.svg     # 应用图标的**唯一源文件**（手写矢量，透明底）
│   ├── app.ico             # 由 tools/build-icon.ps1 从 icon.svg 生成（不要手改）
│   ├── App.xaml / .cs      # 启动：中文区域 + 应用主题；--export-manifest（发布流程用）
│   ├── MainWindow.xaml / .cs
│   ├── Models/             # FolderItem, FolderGroup (v3), FoldersConfig (v3), AppSettings
│   ├── Services/           # Win32 P/Invoke, Clipboard, KeyboardInjector(SendInput),
│   │                       #   ExplorerLauncher/ExplorerDriver/ExplorerTabBar（事件驱动开标签 + UIA 缓存）,
│   │                       #   PathRules, FolderItemConverter, LaunchResult,
│   │                       #   SettingsService, UpdateService, UpdateRunner/UpdateHelper（--apply-patch 覆盖）,
│   │                       #   DwmHelper, ConfigLocator, AppVersion,
│   │                       #   PathExpander（%变量% 展开）、DefaultFolders（首次运行生成默认目录），
│   │                       #   AppManifest（app 清单）、AppUpdateService（增量更新）
│   ├── Theme/              # Fluent 设计系统：Colors.Light/Dark.xaml, Controls.xaml, ThemeManager.cs
│   ├── Views/              # SettingsWindow.xaml / .cs（设置面板），
│   │                       #   TextInputDialog / ConfirmDialog / DialogHelper（Fluent 对话框）
│   ├── ViewModels/         # ObservableObject, RelayCommand, MainViewModel, SettingsViewModel
│   └── Localization/       # Strings.cs（全部界面文案）
├── QuickLauncher.Tests/    # xUnit 测试（配置解析 / 剪贴板 / 路径规则 / 设置 / 更新 / 增量更新 / 窗口冒烟）
├── installer/              # WiX 安装包工程（MSI）+ 安装引导器
│   ├── QuickLauncher.wxs
│   ├── QuickLauncher.Installer.wixproj
│   └── Bootstrapper/       # net48 引导器（内嵌 MSI，缺 .NET 运行时时按需下载）
├── tools/                  # 开发辅助脚本（截图自检、图标构建等）
├── docs/                   # README 截图（screenshot.png / screenshot-tabs.png，脚本可重生成）
├── README.md               # 用户快速指南（英文）
├── README.zh-CN.md         # 用户快速指南（中文）
├── SECURITY.md             # 安全策略与数据流向说明
├── CONTRIBUTING.md         # 贡献指南
├── LICENSE                 # MIT
└── AGENTS.md               # 本文件：项目规范（agent 通用，所有 agent 共用）
```

## 跑法

**推荐（WPF）**：
- VS Code：F5 启动调试
- 直接跑：双击 `QuickLauncher.Wpf/bin/Debug/net10.0-windows/QuickLauncher.exe`

**或用 v1.0 PowerShell**：
- 直接双击 [run.bat](run.bat)。控制台窗口会自动 3 秒后关闭。

**验证（改完必跑）**：
```bash
dotnet build QuickLauncher.sln -c Release      # 必须 0 警告 0 错误
dotnet test QuickLauncher.Tests/QuickLauncher.Tests.csproj
# 改了界面时，额外做一次「看得见」的检查（截图）：
powershell -ExecutionPolicy Bypass -File tools/screenshot.ps1 -Out shot.png
```
> `TreatWarningsAsErrors=true` 已开：任何警告都会让构建失败。

**目标框架**：`net10.0-windows`（.NET 8 已于 2026-11 结束支持，不再收安全补丁）。

**发布**（release.yml 的手动版；两种产物共用同一份代码，只是 publish 参数不同）：
- 安装版 = 框架依赖目录发布（app 文件约 1.5MB，需 .NET 10 桌面运行时）：
  `dotnet publish QuickLauncher.Wpf/QuickLauncher.Wpf.csproj -c Release -r win-x64 --self-contained false`
- 便携版 = 单文件自包含（约 60MB）：把 `false` 改成 `true`，加
  `-p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true`

## Fluent 设计规范（界面改动必须遵守）

这是本项目的**界面宪法**。任何新页面、新控件都要按这里的规则做，不要引入第三方 UI 库。

### 1. 颜色：只用意义 token，不写死色值

- 浅色 / 深色两套配色在 `QuickLauncher.Wpf/Theme/Colors.Light.xaml` 和 `Colors.Dark.xaml`，
  **两边的 key 必须完全一致**
- 控件样式里一律用 `{DynamicResource XxxBrush}`（**不能**用 StaticResource，否则切主题不换肤）
- 常用 token：
  | 用途 | token |
  |---|---|
  | 窗口底色 | `ApplicationBackgroundBrush` |
  | 卡片底色 | `CardBackgroundFillColorDefaultBrush` |
  | 控件底色 / 描边 | `ControlFillColorDefaultBrush` / `ControlStrokeColorDefaultBrush` |
  | 主文字 / 次文字 | `TextFillColorPrimaryBrush` / `TextFillColorSecondaryBrush` |
  | 强调色（主按钮） | `AccentFillColorDefaultBrush` |
  | 强调色上的文字 | `AccentTextColorBrush` |
  | 分隔线 | `DividerStrokeColorDefaultBrush` |

### 2. 字体与字阶

- 字体栈（`Theme/Controls.xaml`）：`Segoe UI Variable Text, Microsoft YaHei UI, Segoe UI`（正文）
  / `Segoe UI Variable Display, Microsoft YaHei UI, Segoe UI`（标题）
  —— 拉丁字形走 Segoe UI Variable，**中文必须显式回落 Microsoft YaHei UI**；
  不写回落链的话中文会落到随机的系统兜底字体，这就是“看着不像系统字体”的根因
- 字阶（`Theme/Controls.xaml` 里的样式）：Display 28 / Title 20 / Subtitle 16 / Body 14 / Caption 12
- **不要自己写 `FontSize`**，用 `Style="{StaticResource FluentTitleText}"` 这类样式
- 窗口上设 `TextOptions.TextFormattingMode="Display"`（ClearType），跟原生应用一致

### 3. 形状与间距

- 圆角：控件 4px、卡片 8px、窗口 8px（DWM 圆角，Windows 11 生效）
- 间距：4px 栅格（4 / 8 / 12 / 16 / 20 / 24）
- 卡片用 `Style="{StaticResource FluentCard}"`，不要自己写 Border

### 4. 控件样式清单（`Theme/Controls.xaml`）

| 用途 | 样式 |
|---|---|
| 主操作按钮 | `FluentAccentButton` |
| 次要按钮 | `FluentStandardButton` |
| 无边框按钮 | `FluentSubtleButton` |
| 下拉框 | `FluentComboBox` |
| 开关 | `FluentToggleSwitch` |
| 输入框 | `FluentTextBox` |
| 卡片 | `FluentCard` |
| 链接按钮 | `FluentLinkButton` |
| 进度条 | `FluentProgressBar` |
| 图标文字 | `FluentIcon` / `FluentIconLarge`（Segoe Fluent Icons 字形） |
| 图标按钮 | `FluentIconButton`（32×32，只有图标，配 ToolTip） |
| 文本 | `FluentTitleText` / `FluentSubtitleText` / `FluentBodyText` / `FluentStrongBodyText` / `FluentCaptionText` |

### 4.1 图标

- 图标字体用系统自带的 **Segoe Fluent Icons**（`IconFontFamily`），**不要引第三方图标库**
- 常用字形：设置 `E713`、新增 `E710`、编辑/重命名 `E70F`、删除 `E74D`、保存 `E74E`、
  播放 `E768`、停止 `E71A`、上箭头 `E70E`、下箭头 `E70D`、同步 `E895`
- 图标文字用 `Style="{StaticResource FluentIcon}"`，**不要写死 `Foreground`**——
  让它继承按钮的文字色（强调按钮上的图标自动变强调色上的文字色）
- 列表行里的文件夹图标用矢量 `Path`（不要用字符 Emoji，会被渲染成彩色）

### 5. 主题切换

- 用户可选：跟随系统 / 浅色 / 深色（设置面板）
- 实现在 `Theme/ThemeManager.cs`：整体替换配色字典 + 通知窗口重新应用 DWM 深色标题栏
- 系统深浅色读 `HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize\AppsUseLightTheme`

### 6. 文案：全中文，且集中在 `Localization/Strings.cs`

- **所有**界面文字（按钮、状态栏、弹窗、错误提示）都从 `Strings` 取，不要把中文散落在 XAML 和代码里
- XAML 里用 `{x:Static loc:Strings.XXX}` 引用（需加 `xmlns:loc="clr-namespace:QuickLauncher.Wpf.Localization"`）
- 以后要加英文 / 其他语言，只改这一个文件
- **产品名固定叫 `Quick Launcher`，不翻译**（`Strings.AppTitle`）；界面其它文案保持中文

### 7. 对话框：必须用本应用风格的，不要用系统弹窗

- 输入类 → `DialogHelper.ShowInput(...)`（`Views/TextInputDialog`）
- 确认类 → `DialogHelper.ShowConfirm(...)`（`Views/ConfirmDialog`）
- **不要用** `System.Windows.MessageBox` / `Microsoft.VisualBasic.Interaction.InputBox`：
  它们是 WinForms 系统弹窗，不跟随主题、深色模式下是亮色、圆角与字号都不一致
- `OpenFolderDialog`（选文件夹）是 Win11 原生对话框，可以直接用

### 8. 颜色透明度：8 位颜色是 `#AARRGGBB`

- 透明度在**最前面**：`#0AFFFFFF` = 4% 白，`#2460CDFF` = 14% 强调色
- 写反了（`#FFFFFF0A`）会变成不透明的荧光黄绿色——改配色时务必核对

## 应用图标

- **唯一源文件**：`QuickLauncher.Wpf/assets/icon.svg`（手写矢量，1024×1024，透明背景，**不要底板**）
- **构建**：`powershell -ExecutionPolicy Bypass -File tools/build-icon.ps1`
  - 产出 `QuickLauncher.Wpf/app.ico`（16/24/32/48/64/128/256 七种尺寸）
  - 产出 `QuickLauncher.Wpf/assets/icon-N.png` 和 `shots/icon/preview-*.png`（本地预览，已 git 忽略）
  - 依赖 ImageMagick（`magick`，自带 librsvg 渲染器）
- **不要手改 app.ico**（二进制）——改 SVG 后重跑脚本
- **设计语言**：Windows 11 / Fluent 2 风格的**扁平应用图标**——大圆角方块主体、
  纯平面（无 3D、无拟物插画、无高光层）、元素用**胶囊 / 圆头线条**表达，
  一处**极简小表情**提供人格。**不要**做成厚重的立体文件夹插画。
- 图标语义：

  | 部件 | 参数 | 颜色 | 含义 |
  |---|---|---|---|
  | 主体圆角方块（整体 -4° 微倾） | `x=96 y=120 w=832 h=768 rx=170` | 渐变 `#3A96EA → #1A63C7` | 文件夹 / 应用本体 |
  | 白色胶囊（标签区） | `x=132 y=200 w=676 h=112 rx=56` | `#FFFFFF` | 已打开的标签页容器 |
  | 三个彩色标签（同一水平线） | `rx=28 h=56` | `#A78BFA` / `#3ED0C0` / `#7FC0F5` | 多个标签页 |
  | 两条文件线 | `rx=13 h=26`，左边缘 x=166 与首个标签对齐 | `#FFFFFF` | 文件列表 |
  | 笑脸（两圆点 + 上扬笑弧） | 圆点 `r=34`，右下眼抬高、笑弧右上扬 | `#FFFFFF` | 人格：正在看向加号 |
  | 加号（+14° 右倾，部分破框） | 线宽 34，长 120 | `#FFFFFF` | 新增一个标签 |
  | 右上投影 | blur 16，offset (20,-18)，opacity .33 | `#0E2E52` | 让破框的白色加号在白底上仍可辨 |

- **破框加号必须配右上投影**——白加号伸出蓝底后没有边界，靠阴影托底
- **阴影用 `feGaussianBlur + feOffset + feFlood + feComposite + feMerge` 手工链**，
  不要用 `feDropShadow`（librsvg 2.40 支持不完整）
- 改了图标要跑一次 `dotnet build QuickLauncher.sln -c Release`（`ApplicationIcon` 变了，exe 图标才更新）
- 标题栏图标由 `MainWindow.LoadIcon()` 从 `BaseDirectory/app.ico` 运行时加载

## 改配置

**改本地的 [folders.json](folders.json)**——v3 格式（多组）：

> `folders.json` 是个人配置，**已 git 忽略**（不入库）；仓库里只保留模板 `folders.example.json`。
> 新克隆后先 `copy folders.example.json folders.json` 再改成自己的路径（**可选**）。
> 找不到 `folders.json` 时：
> - 程序会按当前用户**真实存在**的目录（桌面 / 文档 / 下载）生成一个「默认」分组（`DefaultFolders`），
>   不会出现打不开的占位路径；
> - 找到 `folders.example.json` 时，里面的 `%USERPROFILE%` 会被展开（`PathExpander`），
>   展开后不存在的路径会被丢弃，剩下空的就用真实目录兜底；
> - 此时点 Save 不会覆盖模板，而是写到同目录的 `folders.json`。
> - C# 与 PS 两边行为一致（PS 里同样展开 `%变量%` 与 `YourName` 占位符）。

```json
{
  "groups": [
    {
      "name": "默认",
      "folders": [
        { "path": "%USERPROFILE%\\Desktop" },
        { "path": "%USERPROFILE%\\Documents" }
      ]
    },
    {
      "name": "工作",
      "folders": [
        "D:\\Work",
        "D:\\Project"
      ]
    }
  ],
  "activeGroup": "默认"
}
```

- **字段名必须小写**（`groups` / `activeGroup` / `name` / `folders`）—— WPF 用 `[JsonPropertyName]` 锁定；v1.0 PS 用 `Where-Object` 按小写名匹配
- **v3 的 `folders` 是对象数组**（`{"path": "..."}`）—— 这是 WPF Save 写出的形状；纯字符串数组也接受（`FolderItemConverter` 兼容）
- **v1.0 PS 必须同时接受两种形状**（`launcher.ps1` 里用 `$paths` 归一化）—— 否则 WPF 存过的 v3 文件 PS 读不了
- **新增/修改配置格式时，C# 和 PS 两边都要同步改，并补测试**（`QuickLauncher.Tests/`）
- **`activeGroup`**：当前活动的组名（v1.0 PS 启动时按这个名字找组；找不到 fallback 到第一组）
- **向后兼容**：旧 v2 格式 `{ "folders": [...] }` 仍能读——WPF 自动包装为 "默认" 组；v1.0 PS 用 v2 fallback 分支
- **路径不存在** → 跳过（控制台会显示 [MISS]）
- **同一分组里允许重复路径**（故意允许：同一个目录开多个标签是合法用法，
  早期版本就去掉了去重，v1.4.1 恢复）——**不要**再写去重 / 去重检查
- **路径里可以写 `%USERPROFILE%` 等环境变量**，读取时展开（C# `PathExpander` / PS 同逻辑）
- 在 WPF app 里增/删/重命名组更直观：直接 UI 操作 → Save
- **「默认」分组不允许重命名**（`MainViewModel.IsDefaultGroup`）：它是内置锚点，
  重命名按钮直接置灰，悬浮提示写明原因

**v2 旧格式**（仍可读，不推荐长期用）：
```json
{ "folders": ["C:\\path1", "C:\\path2"] }
```

## 应用设置（settings.json）

- 文件名 `settings.json`，**与 folders.json 同目录**（`ConfigLocator.ResolveSettingsPath`）
- 字段（全小写）：
  | 字段 | 类型 | 含义 |
  |---|---|---|
  | `theme` | `"System"` / `"Light"` / `"Dark"` | 界面主题，默认 `System` |
  | `autoLaunchOnStartup` | bool | 启动应用后自动打开上次分组 |
  | `checkUpdateOnStartup` | bool | 启动时自动检查更新（默认关，避免未经允许联网） |
  | `autoExitAfterLaunch` | bool | 启动（开 Tab）完成后自动退出程序（默认关） |
- 写入用原子写（临时文件 + `File.Replace`），文件损坏时回退默认值，**不能因为设置坏了导致应用起不来**
- 同样 git 忽略

## 安装包与更新

### 发布产物（release.yml）

| 产物 | 体积 | 用途 |
|---|---|---|
| `QuickLauncher-Setup.exe` | **~0.6MB** | **推荐**：安装引导器，内嵌 MSI，缺运行时时自动下载 |
| `QuickLauncher-Setup-<版本>.msi` | **~0.6MB** | MSI 本体（给想 `msiexec /i ... /qn` 静默部署的人） |
| `QuickLauncher-<版本>-app.zip` | **~0.3MB** | **增量包**：只含 app 自己那几个文件 |
| `QuickLauncher.exe` | ~60MB | 便携版（单文件，双击即用，自带运行时） |

- **安装版是框架依赖发布**（apphost + `QuickLauncher.dll` + json，共 ~1.5MB）：
  .NET 10 Desktop Runtime 装在机器上，应用本身不携带运行时。
  没装过的机器由**引导器**（`installer/Bootstrapper/`，net48，4.6KB）按需下载运行时（~30MB MSI，官方 CDN）
- **便携版用单文件自包含**（~60MB，自带运行时）——两者共用同一份代码，只是 publish 参数不同
- **增量更新的前提：app 代码必须独立成文件**。单文件发布把 200KB 的 app dll
  塞进 70MB 的 bundle，就只能整包下载（这就是 v1.2.0 每次下 63MB 的原因）
- `folders.example.json` / `README.md` / `LICENSE` 照旧随发布附上

### 增量更新怎么跑

1. 查 GitHub Releases → 找 `*-app.zip`（便携版则找 `QuickLauncher.exe`）
2. 下载 → 校验 release 附件的 sha256 → 解压
3. 读包里的 `app-manifest.json`（版本 + 运行时标识 + 每个文件的 sha256）
4. 三道关（`AppUpdateService.BuildPlan`）：
   - **运行时标识不一致**（coreclr.dll 的版本+哈希变了）→ 增量覆盖不了运行时 → **回退整包 MSI**
   - **文件哈希对不上** → 包坏了 → **回退整包 MSI**
   - 都没问题 → 只挑**真正变了的文件**（没变的白拿）
5. 确认后起一个后台助手（`UpdateHelper` → **程序自己**，`--apply-patch`）：
   等本进程退出 → 改名让位 → 覆盖 → 失败回滚 → 重启
   （v1.3.8 起不再用 PowerShell 脚本，理由见「技术约束」）
6. 助手把结果写到 `%TEMP%\QuickLauncher\quicklauncher-update-result.txt`，
   应用下次启动时读它（改名保留成 `.last.txt`，失败在提示条里说明原因），
   并顺手删掉上次留下的 `.qlold` 残留

### 清单从哪来

- `app-manifest.json` **由程序自己生成**：CI 跑 `publish\QuickLauncher.exe --export-manifest publish`
- 清单的生成与解析都在 `Services/AppManifest.cs`——发布端与客户端永远同一份格式，不会漂移
- 清单只管 **app 自己的文件**（`QuickLauncher.*` + `app.ico` + `folders.example.json`），
  .NET 运行时不在清单里（换运行时要整包升级）

### 整包安装（回退路径）

- `msiexec /i <msi> /qb /norestart`，但**由助手脚本执行**：安装前后备份并恢复
  `folders.json` / `settings.json`——旧版安装包的卸载组件会把安装目录整个清空
  （`RemoveFile Name="*"`），升级时用户的配置会被误删
- **新版的 wxs 已经去掉了 `RemoveFile Name="*"`**（MSI 会删自己装的文件就够了，
  不能连用户的配置一起删）

### 其它约束

- **不引入第三方更新库**（NetSparkle 等），只用 .NET 自带的 HttpClient / ZipFile——保持「零第三方依赖」
- **便携版（单文件）没法做增量更新**：没有独立的 dll，检查更新时整包替换 exe（60MB）
- 按用户安装到 `%LOCALAPPDATA%\Programs\QuickLauncher`，**不需要管理员权限**——静默升级不会被 UAC 拦下
- **安装引导器（`installer/Bootstrapper/`）用 net48**：它自己得在“还没装 .NET 10”的机器上能跑，
  而 .NET Framework 4.8 是 Win10/11 自带的。用 net10 写引导器就成死循环了
- 按用户安装的组件必须用 **HKCU 注册表项做 KeyPath**（ICE38）；文件多时靠
  `Package` 的 `MSIINSTALLPERUSER=1` 让整包按用户注册，ICE38 降级为警告
- 卸载清理用 `RemoveFile`（ICE64，在 wixproj 里 `SuppressIces` 降级为警告）

## 工作约定

- **改配置**：直接编辑 `folders.json`（本地文件，git 忽略），不需要碰其他文件
- **改设置**：应用内「设置」面板，或直接编辑 `settings.json`
- **模板与个人配置分离**：`folders.example.json` 入库、`folders.json` 不入库；路径查找顺序 = BaseDirectory → 向上找 `folders.json` → 向上找 `folders.example.json`（C# `ConfigLocator.ResolveConfigPath` 与 PS 脚本一致）
- **不要把个人路径提交进仓库**：`folders.json` 已在 `.gitignore`，别用 `git add -f`
- **调试**：`run.bat` 里的 `pause` 是**给最终用户看的**（保留！），不要删
- **日志**：PS 入口写 `launcher.log`，WPF 入口写 `quicklauncher.log`，都在配置文件旁边
- **加新功能**：先在本文档底部"可能的扩展"加一行说明，再写代码
- **界面改动**：先读上面的「Fluent 设计规范」，改完跑一次截图自检（`tools/screenshot.ps1`）
- **「启动完成后自动退出」改完要跑端到端**：`powershell -ExecutionPolicy Bypass -File tools/test-auto-exit.ps1 -Mode On`
  （真点一次「启动」，验证程序自己退出了）和 `-Mode Off`（验证它没退出）。
  该脚本会临时改 bin 目录里的 settings.json，跑完自动还原
- **主窗口布局约定**：没有页头标题区，也没有底部固定状态栏——
  顶部直接是「分组」工具行，底部只有命令栏（添加/移除/上移/下移 + 停止/保存/启动）。
  **设置齿轮放在顶部工具行，紧挨「分组」下拉框右侧**（不跟主操作按钮挤在底部命令栏里），
  `AutomationId` 仍是 `SettingsButton`（截图脚本和更新端到端脚本靠它定位）。
  状态反馈走**列表卡片左下角的浮动提示条**（`MainViewModel.ShowStatus`，
  4 秒自动消失；错误类用 `sticky: true` 常驻）。加载完成这类"日常状态"
  不弹提示（`Status` 只赋值、不调 `ShowStatus`），别再加回固定状态栏。
- **文件夹列表交互**（v1.5.0 新增）：
  - **拖动排序**：按住列表里的条目拖动 → 出现强调色插入指示线 → 松手重排。
    鼠标手势在 `MainWindow.xaml.cs`（`OnGridPreviewMouseLeftButtonDown` /
    `OnGridPreviewMouseMove` / `OnGridDragOver` / `OnGridDrop`），
    **真正的重排在 `MainViewModel.ReorderFolder(item, insertIndex)`**——
    `insertIndex` 是「按当前列表算的插入点」（**含被拖动的条目自己**：
    拖到第 3 项之后 = 4）。
  - **双击换路径**：双击条目 → 原生 `OpenFolderDialog` 选新目录 →
    `MainViewModel.ChangeFolderPath(item, path)` 改的是**同一个 `FolderItem` 对象**
    （分组里那一份），不重建列表。
  - **DataGrid 关掉了行虚拟化**（`EnableRowVirtualization="False"` +
    `VirtualizingPanel.IsVirtualizing="False"`）——一行一个文件夹，数量有限，
    而插入指示线要按真实行位置算，虚拟化会让行容器拿不到。
  - 改完跑 `powershell -ExecutionPolicy Bypass -File tools/test-drag.ps1`
    （真起进程、真拖、真双击；脚本会临时换掉 bin 目录里的 folders.json，跑完自动还原），
    以及 `dotnet test`（`ReorderTests` 覆盖了重排与换路径的规则）。
- **设置面板**：只保留「外观 / 启动 / 关于」三块，不暴露配置文件路径
  - 「启动」块有三个开关：启动时自动打开上次分组 / 启动时自动检查更新 /
    **启动完成后自动退出程序**（`autoExitAfterLaunch`）
- **自动退出规则**（v1.4.0 新增，判定逻辑集中在 `Services/AutoExitPolicy.cs`）：
  - **只有成功打开资源管理器窗口才退出**（`LaunchResult.Succeeded`）
  - 失败（没路径 / 路径全不存在 / 没找到窗口）或被用户「停止」→ **不退出**，
    留在窗口里报错，否则用户看不到出错原因就发现程序没了
  - 成功后**等 1.5 秒**再退（`MainViewModel.AutoExitDelayMs`），
    让用户看到「已完成」的状态提示，也给 explorer 一点缓冲
  - 手动点「启动」和设置里的「启动时自动打开上次分组」走同一条路径，行为一致
  - 退出由 `MainWindow` 收 `MainViewModel.AutoExitRequested` 事件后调
    `Application.Current.Shutdown()`——ViewModel 不直接碰 Application
- **更新链路改动**：先读「安装包与更新」；改完必须跑 `IncrementalUpdateTests` 与 `UpdateHelperTests`
  （助手是真跑一个子进程的，不是假测）
- **更新链路改动还要跑一次离线端到端**：`powershell -ExecutionPolicy Bypass -File tools/test-update-local.ps1`
  ——它在本机起一个假「发布源」（publish 两个版本 + 假 GitHub API + 127.0.0.1 静态服务），
  真的点一次「检查更新 → 确定」，然后校验版本号变了、结果文件是 ok、没有残留。
  **不要为了验证去连 GitHub 下载**：慢、还依赖网络。

## 技术约束（不要轻易碰）

下面这些是经过几轮验证才稳定的，改了可能就坏：

### 开标签页的性能与可靠性（v1.6.0 重写）

- **一律靠“等真实状态”，不要固定 sleep**——旧实现“Ctrl+T → 睡 800ms → Ctrl+L → 睡 400ms …”
  开 3 个标签页硬等十几秒，绝大部分时间在干等。现在全程轮询：
  窗口出现了？标签栏就绪了？标签数涨了？导航完成了（窗口标题变了）？
  一满足就立刻走下一步（`ExplorerDriver.WaitUntil`）。
  实测同一台机器同一脚本：**11394ms → 3138ms**（3.6 倍）
- **UI Automation 必须缓存**（`ExplorerTabBar` 的 `TabViewCache`）——
  未缓存的 `root.FindFirst(TreeScope.Descendants, ...)` 会遍历整棵 UI 树，
  在文件很多的文件夹里**单次 335ms**（Windows\System32 量级）；
  缓存后查标签数只要 **2.5ms**。旧实现每个标签页都付一次全树遍历的钱，
  这就是开多个标签页时 CPU 占用高、界面发卡的根因
- **抢前台只能做一次，且要带 AttachThreadInput**——
  反复调 `BringToForeground` 会打断 Explorer 的按键投递，
  实测**第一个标签页经常丢路径**（Ctrl+L 被吞）。
  正确做法：先查 `GetForegroundWindow()==hwnd`，不是才抢一次；
  抢的时候把自己的线程临时挂到前台线程上借权限
- **导航失败的补救 = 重开一个标签页**，不是在旧标签页上重试——
  旧标签页可能处于“输入框没收下粘贴”的坏状态，在它上面再试多少次都没用
- **新标签页的地址栏没可靠就绪信号**——实测“等焦点”“等内容为空”“固定等 300ms”
  三种判据都不稳定。现在用“固定等 300ms + 失败重开标签页”，
  这是实测下来最稳的组合（详见 `ExplorerDriver.FocusAddressBar` 注释）
- **发送按键用 `SendInput`（`KeyboardInjector`），不用 WinForms `SendKeys`**——
  SendKeys 属于 WinForms，为了用它得把整个 WinForms 拖进发布产物（+25MB）；
  而且 SendInput 能用 `KEYEVENTF_UNICODE` 直送字符，绕开输入法和键盘布局。
  **注意**：`INPUT` 结构体在 x64 上必须是 **40 字节**（联合体按 MOUSEINPUT 布局）；
  写成 32 字节会静默失败（踩过）
- **不要自己造 UI 的点击/导航信号**：以“窗口标题变化”作为“导航完成”的判据——
  读标题是一次 Win32 调用，免费；且与语言无关（只判“变了”，不解析内容）
- **不要给 Finder / 地址栏写 UIA 的 SetValue 导航**——实测 Explorer 的地址栏
  ValuePattern 不可靠（写进去有时不生效）；老老实实走 Ctrl+L + 粘贴 + Enter

### 其它通用约束

- **不要改 launcher.ps1 里的调用序列**（Ctrl+T → Ctrl+L → 剪贴板粘贴 → Enter）—— 这套是绕开中文 IME 拦截 `\` 字符的关键
- **PS 入口本来就是「启动完就退出」**（run.bat 的控制台窗口自己关），所以设置里的
  「启动完成后自动退出」只影响 WPF 入口——两边行为天然一致，不用改 PS 脚本
- **不要装第三方软件**（QTTabBar 等）—— 走原生 Win11 路径，避免兼容性问题
- **不要在 folders.json 路径里用网络盘 UNC 路径**（`\\server\share`）—— 启动慢、容易超时，且会触发 SMB 认证泄露凭据。**代码层已强制拒绝**（`PathRules`，C#/PS 同步）
- **剪贴板必须全格式快照**（`ClipboardService.Capture()`）—— 只存文本会把用户复制的文件/图片永久清掉
- **配置写入必须原子**（`WriteConfigAtomic`：临时文件 + `File.Replace`）并保留 `folders.json.bak`——直写半截会丢配置
- **必须只对本次启动新建的窗口发按键**（先快照已有 CabinetWClass，再找新 hwnd）——否则 Tab 会开到用户已有的别的窗口
- **explorer.exe 用绝对路径调用**（`%WINDIR%\explorer.exe`），不走 PATH 解析
- **PowerShell 5.1** 兼容性是硬要求（Windows 默认 PS），脚本不能依赖 PS 7+ 特性
- **JSON 字段名必须小写**——`System.Text.Json` 默认 PascalCase 序列化会让 WPF 写出的 JSON 自己读不回（自残循环）。所有 Model 都用 `[JsonPropertyName("lowercase")]` 锁定
- **Model 集合属性必须 public setter（`{ get; set; }`），不能用 init-only getter**——`{ get; }` + `PropertyNameCaseInsensitive = true` 时 `System.Text.Json` 会反序列化出 0 items（dotnet/runtime quirk）。详见下面 "System.Text.Json 已知陷阱"
- **C# Models 和 v1.0 PS 读 schema 逻辑必须 1:1**——v1.0 PS 读 `groups[activeGroup].folders` 与 C# 一样；改一个必须同步
- **主题资源必须用 pack URI 加载**（`ThemeManager.PackUri`）——相对路径会按「入口程序集」解析，测试宿主里会找不到资源
- **不要开 Mica 背景**——WPF 透明窗口（`Background=Transparent`）上画圆角卡片会有 1px 白边渲染瑕疵（深色主题下非常明显）。用 Fluent 分层纯色背景 + DWM 圆角 + 沉浸式深色标题栏（`DwmHelper`）
- **DWM 圆角 / 深色标题栏依赖 `app.manifest`** 里的 `supportedOS` 声明，别删
- **不要用 `MessageBox` / `Interaction.InputBox`**——改用 `DialogHelper.ShowInput / ShowConfirm`（本应用风格的 Fluent 对话框）。系统弹窗不跟随主题，深色下是亮色，跟界面格格不入
- **更新助手不许用脚本**（v1.3.8 起：助手就是程序自己，`--apply-patch` / `--install-msi`）——
  脚本能不能跑取决于机器的**执行策略**（默认 Restricted，直接拦 .ps1）、
  脚本里的中文会被 **ANSI 解码**搞坏、参数还要过一遍 **Windows 转义规则**（目录名末尾的 `\`
  会把 `-Files` 一起吞掉 → 助手“成功”地一个文件都不换）。这三个坑都**失败得很安静**，
  用户只看到「程序关了、版本没变」（v1.3.3 / v1.3.4 / v1.3.5 三次连踩）。
  现在整条链路是纯 .NET 代码：没有策略、没有编码、没有 shell 转义。
- **启动子进程必须用 `ProcessStartInfo.ArgumentList`，不能手拼命令行字符串**——`AppContext.BaseDirectory` 末尾一定带 `\`，手拼的 `…\"` 会被 Windows 参数解析当成转义引号。测试里必须用**带尾部反斜杠**的 `TargetDir` 才测得出来
- **助手进程要有心跳标记**（助手写 `started.txt`，主程序等它出现）——助手起不来时主程序要报错并留在原地，不能默默退出
- **覆盖运行中的 exe/dll 靠“改名让位”**：复制成 `.qlnew` → 旧文件改名成 `.qlold` → 新文件改名到位 → 成功后删 `.qlold`。Windows 允许给已加载的镜像改名（加载器用 `FILE_SHARE_DELETE` 打开的），但**不给 DELETE 权限** → `.qlold` 在助手进程里删不掉，要由**下次启动的应用**删（`UpdateRunner.CleanupLeftovers`）
- **app 代码必须独立成文件**（安装版用目录布局，不是单文件）——单文件发布把 app dll 塞进 bundle，就只能整包更新（63MB/次）
- **不要用 `RemoveFile Name="*"` 清理安装目录**——那会把用户的 folders.json 一起删掉
- **链接按钮（`FluentLinkButton`）的文字必须垂直居中**：它的模板里 `ContentPresenter`
  不写 `VerticalAlignment` 的话，文字会贴着控件顶部——同行并排放标准按钮时基线就错位了
  （WPF 的 `Button` 默认 `VerticalContentAlignment=Center`，`ContentPresenter` 不继承）
- **ComboBox 的 ItemTemplate 里必须显式写 `Foreground`**——ComboBox 关闭状态下展示的内容**不会**继承 ComboBox 的 Foreground（深色主题下会变黑字）
- **8 位颜色是 `#AARRGGBB`**（透明度在最前）——写反了会得到荧光黄绿色
- **界面文案一律从 `Strings` 取**（XAML 用 `{x:Static loc:Strings.XXX}`）——不要在 XAML 里硬编码中文
- **主项目不再引用 WinForms**（v1.6.0 起）——**别为了用 SendKeys 之类把它加回来**，
  那会让发布产物多 25MB。发按键用 `KeyboardInjector`（SendInput）；
  引导器（`installer/Bootstrapper/`）是独立项目，用 WinForms 没问题

## 故障排查

| 症状 | 原因 | 修法 |
|---|---|---|
| WPF 启动崩溃 / 编译错 `Application` 歧义 | 同时引用了 WPF 和 WinForms | App.xaml.cs 顶部用 `using Application = System.Windows.Application;` |
| WPF 启动崩溃 / 编译错 `Clipboard` 歧义 | 同上 | ClipboardService.cs 用完全限定名 `System.Windows.Clipboard.XXX()` |
| WPF 启动后 ComboBox 显示 "默认"，但 DataGrid 空、状态栏 "Loaded 1 group(s), active: 默认 (0 folders)" | `FolderGroup.Folders` 是 init-only getter（`{ get; }`）—— 配合 `JsonReadOpts.PropertyNameCaseInsensitive = true` 时 System.Text.Json 反序列化返回 0 items（dotnet/runtime quirk, .NET 8 已复现） | `FolderGroup.Folders` 必须用 `{ get; set; }`（public setter）。`FolderItem.Path` 必须标 `[JsonPropertyName("path")]`（同其他 Model 锁小写）。 |
| WPF 启动后 ComboBox 空、DataGrid 空、状态栏 "Empty or invalid folders.json" | WPF 写出的 v3 字段是大写（System.Text.Json 默认 PascalCase），Load 找不到 | Models 已用 `[JsonPropertyName("lowercase")]` 锁定；删 `bin/.../folders.json` 让根 `folders.json` 重新同步 |
| 改了根目录 `folders.json`，但 Debug / Release / publish 启动看到的还是旧内容 | `csproj` 把根目录的 `folders.json` 复制到每个 `bin/...` 目录；Save 写在 BaseDirectory | `MainViewModel.ConfigPath` 现在**优先用 BaseDirectory**（publish 拷到任何地方都能跑），**BaseDirectory 不存在时向上找**项目根的 `folders.json`（共享一份） |
| **界面启动就崩：'#FFxxxxxx' 不是 'BorderBrush' 的有效值** | 控件模板里的 DynamicResource 指向了 **Color 而不是 Brush**（或 key 拼错） | 模板里只允许用 `...Brush` 结尾的 key；改完必须跑 `WindowSmokeTests`（会强制布局，能抓出这类错） |
| **深色主题下卡片四周有 1px 白边** | WPF 透明窗口 + 圆角卡片的渲染瑕疵 | 已改用纯色背景（不开 Mica）；不要回退到 `Background=Transparent` |
| 主题切换后控件没换色 | 模板里用了 StaticResource 引用颜色 | 改成 `{DynamicResource XxxBrush}` |
| **深色模式下 ComboBox 里的字变成黑字** | ComboBox **关闭状态**下展示的内容不继承 ComboBox 的 Foreground（ItemTemplate 里的 TextBlock 拿到的是默认黑） | ItemTemplate 里显式写 `Foreground="{DynamicResource TextFillColorPrimaryBrush}"`；别指望继承 |
| **深色模式下选中行 / 悬停底色变成荧光黄绿** | 8 位颜色写成了 `#RRGGBBAA`，实际 XAML 是 `#AARRGGBB` | 改成 `#0AFFFFFF`（4% 白）/ `#2460CDFF`（14% 强调色） |
| 弹窗一闪而过（PowerShell 入口） | 双击了 `launcher.ps1` 而不是 `run.bat` | 双击 `run.bat` |
| 开了多个独立窗口，Tab 没合并 | 第一个 explorer 还没加载完，SendKeys 路由错 | 重新跑一次（explorer 已常驻，速度会快） |
| Tab 路径里 `\` 变 `、` | 中文输入法拦截 | launcher 已用剪贴板粘贴绕过；如果还出现，临时切到英文输入法再跑 |
| 某个路径 [MISS] 跳过 | 路径不存在或拼错 | 检查 `folders.json` 里的拼写、盘符是否存在 |
| 完全没动 | explorer 卡死 / 启动失败 | 看 `launcher.log` 末尾的 `[ERROR]` 行；按 Ctrl+Shift+Esc 看 explorer 进程 |
| v1.0 PS 读 v3 时只跑一个组 | `activeGroup` 名字拼错 / 组里没 folders | 检查 `folders.json` 的 `activeGroup` 字段 |
| 新克隆后启动，路径显示 `C:\Users\YourName\...` / 列表是空的 | 没有个人 `folders.json`，读的是模板 `folders.example.json` | 已修：读模板时展开 `%USERPROFILE%`、丢弃不存在的路径，并用当前用户真实目录兜底；仍不对就 `copy folders.example.json folders.json` 改路径 |
| **检查更新报 416（Range Not Satisfiable）** | 本地 `.part` 已经等于文件全长（上一轮其实下完了，只是没改名），续传请求越界 | v1.3.1+ 会自动放弃续传、从头重下；旧版本需手动删 `%TEMP%\QuickLauncher\*.part` |
| **检查更新报「另一个进程正在使用此文件」** | 下载完成后 `File.Move` 时文件流还开着（Windows 改名需要 DELETE 权限） | v1.3.1+ 已修：先关流再改名 |
| 增量包下载失败后自动去下 58MB 整包 | 旧逻辑不区分「没增量包」与「下载失败」 | v1.3.2+ 已修：下载失败直接报错，不回退整包 |
| Tab 开到了别的资源管理器窗口 | 旧逻辑取的是枚举到的第一个 CabinetWClass 窗口 | 已修：启动前快照已有窗口，只认新窗口（不再回退到“第一个窗口”）；仍不对就关掉其他窗口再跑 |
| 用户的复制内容（文件/图片）没了 | 旧逻辑只快照剪贴板文本 | 已修：全格式快照 + 恢复；空剪贴板则恢复为空而不是留下路径 |
| 配置写坏了 / 丢了 | 旧逻辑直写文件 | 已修：原子写入 + `folders.json.bak` 备份 |
| 配置文件在 UNC 网络盘上 | 会被拒绝并记录 `[SKIP]` | 这是有意的（避免 SMB 凭据外泄），改成本地路径 |
| Tab 没建出来，路径跑到了当前标签 | 新建的 Explorer 窗口还没渲染出标签栏，Ctrl+T 被吞 | 已修：等标签栏就绪再发，并校验标签数是否增加、失败重试 3 次 |
| **某个标签停在「主文件夹」而不是目标目录** | 导航没生效（地址栏没收下粘贴） | v1.6.0 起失败时**重开一个标签页**重试（不重试旧标签页）；仍不行看 `quicklauncher.log` 里的 `[WARN]` |
| **第一个标签页的路径丢了** | 反复抢前台打断了 Explorer 的按键投递 | v1.6.0 已修：整个流程只抢一次前台，抢之前先判断是否已是前台 |
| 开多个标签页时 CPU 很高 / 界面发卡 | UIA 每次都全树遍历找标签栏（单次 335ms） | v1.6.0 已修：标签栏元素缓存（2.5ms/次）；见 `ExplorerTabBar` |
| 某个标签没打开，日志报 "Clipboard is busy" | 别的程序占着剪贴板 | 已降级：直接用键盘输入路径；剪贴板恢复逻辑仍会执行 |
| 检查更新提示网络错误 | 断网 / GitHub 限流 | 不影响使用；可到发布页手动下载 |
| 点「确定」后程序退出，但版本没变 | 旧版本的更新助手坏了（脚本被策略拦 / 参数被吞，v1.3.3–v1.3.7） | 手动装一次新版本（`QuickLauncher-Setup-<版本>.msi`），之后的应用内更新就好使了 |
| 更新后安装目录里多了 `.qlold` 文件 | 助手退出前删不掉（旧文件还被占用） | 下次启动会自动删；没删掉也不影响使用 |
| 更新下载完没反应 | 运行中的 exe 无法被替换 | 更新流程会先退出应用再让后台 `msiexec` 安装，等几秒即可 |

## System.Text.Json 已知陷阱（避免重复踩）

- **UseWPF=true 时 ImplicitUsings 不包含 System.IO**——新文件里 `File`/`Path`/`Directory` 要自己 `using System.IO;`（踩过：测试工程和临时控制台都报 CS0103）

- **`ObservableCollection<T>` 嵌套在 `List<Group>` 里 + init-only getter + `PropertyNameCaseInsensitive = true` → 反序列化返回 0 items**。已复现 net8.0 / net10.0。
  - 解药：集合属性**必须**有 public setter（`{ get; set; } = new();`）。`private set` 也不行；`[JsonInclude]` 也不行；去掉 `PropertyNameCaseInsensitive` 也不行（仍读 0）。
  - 推论：Model 集合属性要序列化时**不能用 init-only getter**。
- **JSON 字段名小写是硬要求**：`System.Text.Json` 默认 PascalCase 序列化；Model 必须用 `[JsonPropertyName("lowercase")]` 锁，否则自残循环（写出大写 → 自己读不回）。`JsonWriteOpts` 已加 `PropertyNamingPolicy = JsonNamingPolicy.CamelCase` 作兜底，但**所有 Model 仍应显式标 JsonPropertyName**——这是防御性双保险。
- **`JsonStringEnumConverter` 用于枚举**：设置里的主题用字符串（`"Dark"`）而不是数字，方便手改。

## 可能的扩展（未实现，先记录）

要加任何一个前，先在这里加一行计划：

- **启动完成后自动退出程序**：v1.4.0 已实现 — 设置里可选，失败不退出
- **列表内拖动排序 / 双击换路径**：v1.5.0 已实现 — 拖动重排顺序，双击换目录
- **启动延迟 3.6× + 安装包 58MB → 0.6MB**：v1.6.0 已实现 — 开标签页全事件驱动、
  UIA 缓存、去 WinForms、框架依赖发布 + 安装引导器

- **多预设组**（标签组）：v3.0 已实现 — UI 上能切换不同 folders 集合，schema 升级
- **系统托盘**：常驻托盘，右键选预设
- **开机自启**：放到 `shell:startup` 文件夹
- **拖拽文件夹到窗口**：直接拖进列表，不用弹窗选
- **分组快捷键 / 全局热键**：一键切组并启动
- **窗口置顶 / 每次启动清理旧标签**（现在 Tab 会累积）
- **深色模式 / 主题跟随系统**：v1.1.0 已实现（跟随系统 / 浅色 / 深色）
- **增量更新**：v1.3.0 已实现（app 清单 + 增量包 ~0.3MB，整包 MSI 降级为回退通道）
- **中英文界面切换**：文案已集中在 `Strings.cs`，加语言只是扩展这一个文件

## 红线（绝对不做）

- 删 `folders.json`（配置就丢了，先备份再删）
- 把任何 token / 密码写进配置
- 在 launcher.ps1 里加网络请求
- 把 launcher 改成调第三方软件（除非明确要切换方案并讨论）
- **不要在没告知用户的情况下联网**：只有「检查更新」会访问 GitHub API，且不得上传任何本地信息

## 改了 launcher.ps1 之前要做的

1. 先看 `launcher.log` 确认问题在哪
2. 改完跑一次，验证还能工作
3. 改完把改动在这里（AGENTS.md）的"技术约束"或"故障排查"补一条说明
4. 改完跑 `dotnet test`（PS 逻辑变动也可能有对应测试）

## 改 WPF 代码之前要做的

1. **C# 改动必须和 `launcher.ps1` 1:1 保持一致**——ExplorerLauncher.cs 是 PS 脚本的翻译，改一个必须同步改另一个
2. 改完跑 `dotnet build QuickLauncher.sln -c Release`（0 警告）+ `dotnet test` 验证
3. **界面改动必须看截图**：`powershell -ExecutionPolicy Bypass -File tools/screenshot.ps1 -Out shot.png`，
   深浅两套主题都要看（改 `settings.json` 里的 `theme`）。
   常用参数：
   - `-OpenSettings`：点开设置面板并截它（靠 `AutomationProperties.AutomationId` 定位按钮）
   - `-Click <AutomationId>`：点任意按钮后截弹出的窗口（新建 / 删除分组等对话框）
   - `-ExpandCombo`：展开下拉框，检查选中项配色
   - 脚本里**只能用 ASCII**（PowerShell 5.1 按 ANSI 读 .ps1，中文会解析失败）
4. F5 跑一遍，**至少**：
   - Add 一个新文件夹 → Save → 退出 → 重启 → 数据还在
   - Launch 按钮产生 1 个窗口 + N 个 Tab（剪贴板原内容被恢复）
   - 设置面板能改主题、能保存、重启后仍生效
5. **不要**改 v1.0 PS 脚本的核心序列（Ctrl+T → Ctrl+L → Ctrl+V → Enter）；要改先在这里讨论

## 发布流程

- **CI**：每次推 `main` / 提 PR → `.github/workflows/ci.yml`：Release 构建 + 测试 + `launcher.ps1` 语法检查 + **MSI 能构建出来**
- **Release**：打 `git tag v1.3.2 && git push origin v1.3.2` → `.github/workflows/release.yml` 自动产出
  - `QuickLauncher-Setup.exe`（**安装引导器**，~0.6MB，推荐下载：内嵌 MSI，缺运行时时自动下载 .NET 10）
  - `QuickLauncher-Setup-<版本>.msi`（MSI 本体，~0.6MB，给 `msiexec` 静默部署与更新回退用）
  - `QuickLauncher-<版本>-app.zip`（**增量包**，~0.3MB，应用内更新实际下载的就是它）
  - `QuickLauncher.exe`（便携版，单文件自包含，~60MB）
  - `folders.example.json`、`README.md`、`LICENSE`
  - 工作流会**校验标签与版本号一致**，不一致直接失败
- **发版后要验一次增量更新**（只看“发布成功”不够）：
  1. 装上一版的 MSI
  2. 启动 → 设置 → 关于 → 检查更新 → 确认
  3. 看它下的是几百 KB 而不是 60MB 的便携版整包，且自动重启后版本号变新
  - 这条链路涉及真实网络（GitHub + 代理），单元测试盖不到
- **版本号规则（硬规则）**：`Major.Minor.Patch`
  - **版本号只改一处**：根目录 `Directory.Build.props` 的 `<Version>`（WPF 工程和 MSI 安装包共用）
  - **改功能 / 新增能力 / 配置 schema 变更** → 动**第二位**（Minor）：1.1.0 → 1.2.0
  - **只修 bug / 文档 / 内部重构，行为不变** → 动**第三位**（Patch）：1.1.0 → 1.1.1
  - **第一位（Major）尽量不动**——只在出现破坏性变更（配置格式不兼容、命令行/行为整体重构）时才升，并写进 README 的迁移说明
  - 改版本号后记得同步：README 里的下载链接、AGENTS.md 的技术约束
  - **别忘了打同名 tag**：`git tag v1.1.0`

## WPF + WinForms 混用的歧义陷阱

**主项目（QuickLauncher.Wpf）已不再引用 WinForms**（v1.6.0 起，
`UseWindowsForms=false`）：SendKeys 换成了 `KeyboardInjector`（SendInput），
`OpenFolderDialog` 本来就在 PresentationFramework 里，跟 WinForms 无关。
去掉之后发布产物少 25MB，启动更快、内存更省。

**`installer/Bootstrapper/`（引导器，net48）仍然用 WinForms**——
那是独立的项目（net48 + WinForms 是 Windows 自带的），跟主项目互不影响。

如果将来又要在主项目里加 `UseWindowsForms=true`，下列类会有命名空间歧义：
- `Application` → `System.Windows.Application` vs `System.Windows.Forms.Application`
- `Clipboard` → `System.Windows.Clipboard` vs `System.Windows.Forms.Clipboard`
- `MessageBox` → `System.Windows.MessageBox` vs `System.Windows.Forms.MessageBox`
- `Brush` / `Brushes` → `System.Windows.Media.*` vs `System.Drawing.*`

到那时的处理方式：
- `App.xaml.cs` 顶部加 `using Application = System.Windows.Application;`（别名）
- `ClipboardService.cs` 用完全限定名 `System.Windows.Clipboard.SetText(...)`
- **新写拖拽 / 鼠标代码时，`Point` / `MouseEventArgs` / `DragEventArgs` /
  `DataObject` / `DragDropEffects` 全部有歧义**——在 `MainWindow.xaml.cs` 里用
  `using` 别名钉死（`using Point = System.Windows.Point;` 等），
  别指望「编译不过再改」
- 其余地方一律写完整命名空间（如 `System.Windows.Media.Brush`）

另外：`ApplicationHighDpiMode`（PerMonitorV2）以前靠 csproj 属性设（那是 WinForms 的属性，
为了它得保留 WinForms）。现在改在 `app.manifest` 里声明 `<dpiAwareness>PerMonitorV2</dpiAwareness>`，
效果等价，且不依赖 WinForms。**删 manifest 里的 DPI 声明会让高分屏变模糊。**
