# Quick Launcher

一键打开 Windows 资源管理器，自动以 Tab 形式展示预设的多个文件夹。

## 这个项目是什么

- **目标**：双击 exe / run.bat，1 个 explorer 窗口 + N 个 Tab，每个 Tab 一个预设文件夹
- **用户**：自己用
- **形态**：
  - **WPF 入口**（推荐，v1.0.0）：[QuickLauncher.Wpf/bin/Debug/net10.0-windows/QuickLauncher.exe](QuickLauncher.Wpf/) — 图形界面，多标签组管理（增/删/重命名/切换），点 Launch 启动
  - **PowerShell 入口**（保留）：`run.bat` → `launcher.ps1` — 纯脚本，功能与 WPF 一致（1:1）
- **核心原理**：启动 explorer.exe 后用 Win32 + 剪贴板 + SendKeys 模拟 Ctrl+T / Ctrl+L / Ctrl+V，把多个路径加成 Tab

## 文件结构

```
Quick_Launcher/
├── folders.json            # 本地个人配置（v3 schema）——已 git 忽略，不入库
├── folders.example.json    # 配置模板（入库）：新克隆的起点，含占位路径
├── launcher.ps1            # v1.0 PowerShell 脚本（参考实现，不要删；已升级读 v3 schema）
├── run.bat                 # v1.0 入口：调 powershell 跑 launcher.ps1
├── QuickLauncher.sln       # 解决方案（WPF + 测试）
├── .github/                # CI / Release 工作流、Issue 模板
│   ├── workflows/ci.yml, release.yml
│   └── ISSUE_TEMPLATE/
├── .vscode/                # VS Code 工作区配置
│   ├── tasks.json
│   └── launch.json
├── QuickLauncher.Wpf/      # WPF 项目（net10.0-windows）
│   ├── QuickLauncher.Wpf.csproj
│   ├── App.xaml / .cs
│   ├── MainWindow.xaml / .cs
│   ├── Models/             # FolderItem, FolderGroup (v3), FoldersConfig (v3)
│   ├── Services/           # Win32 P/Invoke, Clipboard, SendKeys, ExplorerLauncher, PathRules, FolderItemConverter
│   └── ViewModels/         # ObservableObject, RelayCommand, MainViewModel
├── QuickLauncher.Tests/    # xUnit 测试（配置解析 / 剪贴板 / 路径规则）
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
```
> `TreatWarningsAsErrors=true` 已开：任何警告都会让构建失败。

**目标框架**：`net10.0-windows`（.NET 8 已于 2026-11 结束支持，不再收安全补丁）。

**发布**（VS Code tasks 里有，或命令行）：
- 框架依赖（~150KB，需 .NET 8 桌面运行时）：`dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true`
- 自包含（~70MB，无运行时依赖）：把 `false` 改成 `true`，加 `-p:EnableCompressionInSingleFile=true`

## 改配置

**改本地的 [folders.json](folders.json)**——v3 格式（多组）：

> `folders.json` 是个人配置，**已 git 忽略**（不入库）；仓库里只保留模板 `folders.example.json`。
> 新克隆后先 `copy folders.example.json folders.json` 再改成自己的路径。
> 找不到 `folders.json` 时，程序会回退读 `folders.example.json`（C# 与 PS 行为一致）；此时点 Save 不会覆盖模板，而是写到同目录的 `folders.json`。

```json
{
  "groups": [
    {
      "name": "默认",
      "folders": [
        { "path": "C:\\Users\\YourName\\Desktop" },
        { "path": "C:\\Users\\YourName\\Documents" }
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
- 在 WPF app 里增/删/重命名组更直观：直接 UI 操作 → Save

**v2 旧格式**（仍可读，不推荐长期用）：
```json
{ "folders": ["C:\\path1", "C:\\path2"] }
```

## 工作约定

- **改配置**：直接编辑 `folders.json`（本地文件，git 忽略），不需要碰其他文件
- **模板与个人配置分离**：`folders.example.json` 入库、`folders.json` 不入库；路径查找顺序 = BaseDirectory → 向上找 `folders.json` → 向上找 `folders.example.json`（C# `ResolveConfigPath` 与 PS 脚本一致）
- **不要把个人路径提交进仓库**：`folders.json` 已在 `.gitignore`，别用 `git add -f`
- **调试**：`run.bat` 里的 `pause` 是**给最终用户看的**（保留！），不要删
- **日志**：PS 入口写 `launcher.log`，WPF 入口写 `quicklauncher.log`，都在配置文件旁边
- **加新功能**：先在本文档底部"可能的扩展"加一行说明，再写代码

## 技术约束（不要轻易碰）

下面这些是经过几轮验证才稳定的，改了可能就坏：

- **不要改 launcher.ps1 里的调用序列**（Ctrl+T → Ctrl+L → 剪贴板粘贴 → Enter）—— 这套是绕开中文 IME 拦截 `\` 字符的关键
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

## 故障排查

| 症状 | 原因 | 修法 |
|---|---|---|
| WPF 启动崩溃 / 编译错 `Application` 歧义 | 同时引用了 WPF 和 WinForms | App.xaml.cs 顶部用 `using Application = System.Windows.Application;` |
| WPF 启动崩溃 / 编译错 `Clipboard` 歧义 | 同上 | ClipboardService.cs 用完全限定名 `System.Windows.Clipboard.XXX()` |
| WPF 启动后 ComboBox 显示 "默认"，但 DataGrid 空、状态栏 "Loaded 1 group(s), active: 默认 (0 folders)" | `FolderGroup.Folders` 是 init-only getter（`{ get; }`）—— 配合 `JsonReadOpts.PropertyNameCaseInsensitive = true` 时 System.Text.Json 反序列化返回 0 items（dotnet/runtime quirk, .NET 8 已复现） | `FolderGroup.Folders` 必须用 `{ get; set; }`（public setter）。`FolderItem.Path` 必须标 `[JsonPropertyName("path")]`（同其他 Model 锁小写）。 |
| WPF 启动后 ComboBox 空、DataGrid 空、状态栏 "Empty or invalid folders.json" | WPF 写出的 v3 字段是大写（System.Text.Json 默认 PascalCase），Load 找不到 | Models 已用 `[JsonPropertyName("lowercase")]` 锁定；删 `bin/.../folders.json` 让根 `folders.json` 重新同步 |
| 改了根目录 `folders.json`，但 Debug / Release / publish 启动看到的还是旧内容 | `csproj` 把根目录的 `folders.json` 复制到每个 `bin/...` 目录；Save 写在 BaseDirectory | `MainViewModel.ConfigPath` 现在**优先用 BaseDirectory**（publish 拷到任何地方都能跑），**BaseDirectory 不存在时向上找**项目根的 `folders.json`（共享一份） |
| 弹窗一闪而过（PowerShell 入口） | 双击了 `launcher.ps1` 而不是 `run.bat` | 双击 `run.bat` |
| 开了多个独立窗口，Tab 没合并 | 第一个 explorer 还没加载完，SendKeys 路由错 | 重新跑一次（explorer 已常驻，速度会快） |
| Tab 路径里 `\` 变 `、` | 中文输入法拦截 | launcher 已用剪贴板粘贴绕过；如果还出现，临时切到英文输入法再跑 |
| 某个路径 [MISS] 跳过 | 路径不存在或拼错 | 检查 `folders.json` 里的拼写、盘符是否存在 |
| 完全没动 | explorer 卡死 / 启动失败 | 看 `launcher.log` 末尾的 `[ERROR]` 行；按 Ctrl+Shift+Esc 看 explorer 进程 |
| v1.0 PS 读 v3 时只跑一个组 | `activeGroup` 名字拼错 / 组里没 folders | 检查 `folders.json` 的 `activeGroup` 字段 |
| 新克隆后启动，路径全是 `C:\Users\YourName\...` / 显示 0 个组 | 没有个人 `folders.json`，读的是模板 `folders.example.json` | `copy folders.example.json folders.json` 后改成自己的路径（模板占位路径不存在会被跳过） |
| Tab 开到了别的资源管理器窗口 | 旧逻辑取的是枚举到的第一个 CabinetWClass 窗口 | 已修：启动前快照已有窗口，优先选新建的 hwnd；仍不对就关掉其他窗口再跑 |
| 用户的复制内容（文件/图片）没了 | 旧逻辑只快照剪贴板文本 | 已修：全格式快照 + 恢复；空剪贴板则恢复为空而不是留下路径 |
| 配置写坏了 / 丢了 | 旧逻辑直写文件 | 已修：原子写入 + `folders.json.bak` 备份 |
| 配置文件在 UNC 网络盘上 | 会被拒绝并记录 `[SKIP]` | 这是有意的（避免 SMB 凭据外泄），改成本地路径 |
| Tab 没建出来，路径跑到了当前标签 | 新建的 Explorer 窗口还没渲染出标签栏，Ctrl+T 被吞 | 已修：等标签栏就绪（UIA 检测）再发，并校验标签数是否增加、失败重试 3 次 |
| 某个标签没打开，日志报 "Clipboard is busy" | 别的程序占着剪贴板 | 已降级：直接用键盘输入路径；剪贴板恢复逻辑仍会执行 |

## System.Text.Json 已知陷阱（避免重复踩）

- **UseWPF=true 时 ImplicitUsings 不包含 System.IO**——新文件里 `File`/`Path`/`Directory` 要自己 `using System.IO;`（踩过：测试工程和临时控制台都报 CS0103）

- **`ObservableCollection<T>` 嵌套在 `List<Group>` 里 + init-only getter + `PropertyNameCaseInsensitive = true` → 反序列化返回 0 items**。已复现 net8.0 / net10.0。
  - 解药：集合属性**必须**有 public setter（`{ get; set; } = new();`）。`private set` 也不行；`[JsonInclude]` 也不行；去掉 `PropertyNameCaseInsensitive` 也不行（仍读 0）。
  - 推论：Model 集合属性要序列化时**不能用 init-only getter**。
- **JSON 字段名小写是硬要求**：`System.Text.Json` 默认 PascalCase 序列化；Model 必须用 `[JsonPropertyName("lowercase")]` 锁，否则自残循环（写出大写 → 自己读不回）。`JsonWriteOpts` 已加 `PropertyNamingPolicy = JsonNamingPolicy.CamelCase` 作兜底，但**所有 Model 仍应显式标 JsonPropertyName**——这是防御性双保险。

## 可能的扩展（未实现，先记录）

要加任何一个前，先在这里加一行计划：

- **多预设组**（标签组）：v3.0 已实现 — UI 上能切换不同 folders 集合，schema 升级
  - 实施细节见上文"改配置"和"技术约束"（v3 schema + JsonPropertyName 锁定小写）
- **系统托盘**：常驻托盘，右键选预设
- **开机自启**：放到 `shell:startup` 文件夹
- **拖拽文件夹到窗口**：直接拖进列表，不用弹窗选
- **分组快捷键 / 全局热键**：一键切组并启动
- **窗口置顶 / 每次启动清理旧标签**（现在 Tab 会累积）
- **深色模式 / 主题跟随系统**（UI 现在是系统默认样式）

## 红线（绝对不做）

- 删 `folders.json`（配置就丢了，先备份再删）
- 把任何 token / 密码写进配置
- 在 launcher.ps1 里加网络请求
- 把 launcher 改成调第三方软件（除非明确要切换方案并讨论）

## 改了 launcher.ps1 之前要做的

1. 先看 `launcher.log` 确认问题在哪
2. 改完跑一次，验证还能工作
3. 改完把改动在这里（AGENTS.md）的"技术约束"或"故障排查"补一条说明
4. 改完跑 `dotnet test`（PS 逻辑变动也可能有对应测试）

## 改 WPF 代码之前要做的

1. **C# 改动必须和 `launcher.ps1` 1:1 保持一致**——ExplorerLauncher.cs 是 PS 脚本的翻译，改一个必须同步改另一个
2. 改完跑 `dotnet build QuickLauncher.sln -c Release`（0 警告）+ `dotnet test` 验证
3. F5 跑一遍，**至少**：
   - Add 一个新文件夹 → Save → 退出 → 重启 → 数据还在
   - Launch 按钮产生 1 个窗口 + N 个 Tab（剪贴板原内容被恢复）
4. **不要**改 v1.0 PS 脚本的核心序列（Ctrl+T → Ctrl+L → Ctrl+V → Enter）；要改先在这里讨论

## 发布流程

- **CI**：每次推 `main` / 提 PR → `.github/workflows/ci.yml`：Release 构建 + 测试 + `launcher.ps1` 语法检查
- **Release**：打 `git tag v1.0.0 && git push origin v1.0.0` → `.github/workflows/release.yml` 自动 publish 自包含单文件 exe 并挂到 GitHub Releases
- **版本号规则（硬规则）**：`Major.Minor.Patch`
  - **改功能 / 新增能力 / 配置 schema 变更** → 动**第二位**（Minor）：1.0.0 → 1.1.0
  - **只修 bug / 文档 / 内部重构，行为不变** → 动**第三位**（Patch）：1.0.0 → 1.0.1
  - **第一位（Major）尽量不动**——只在出现破坏性变更（配置格式不兼容、命令行/行为整体重构）时才升，并写进 README 的迁移说明
  - 改版本号只改 `QuickLauncher.Wpf.csproj` 的 `<Version>`，然后打同名 tag
- **改版本号后记得同步**：README 里的下载链接、AGENTS.md 的技术约束

## WPF + WinForms 混用的歧义陷阱

`UseWPF=true` + `UseWindowsForms=true` 同时启用时，下列类有命名空间歧义：
- `Application` → `System.Windows.Application` vs `System.Windows.Forms.Application`
- `Clipboard` → `System.Windows.Clipboard` vs `System.Windows.Forms.Clipboard`

**强制规则**：
- `App.xaml.cs` 顶部加 `using Application = System.Windows.Application;`（别名）
- `ClipboardService.cs` 用完全限定名 `System.Windows.Clipboard.SetText(...)`
