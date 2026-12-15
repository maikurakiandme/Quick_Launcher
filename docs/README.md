# docs/

README 用的截图。两张都由脚本生成，改界面后重新跑脚本即可更新。

| 文件 | 内容 | 怎么生成 |
|---|---|---|
| `screenshot.png` | 主界面（分组下拉框 + 文件夹列表 + 底部命令栏） | `powershell -ExecutionPolicy Bypass -File tools/screenshot.ps1 -Out docs/screenshot.png` |
| `screenshot-tabs.png` | 资源管理器标签栏横幅：一个窗口、每个文件夹一个标签 | `powershell -ExecutionPolicy Bypass -File tools/screenshot-tabs.ps1` |

## 截图前必读（隐私）

- **截图里不能出现个人文件夹路径**。截之前把 exe 旁边的 `folders.json`
  临时换成一份干净配置（用 `C:\Users\Public\...` 之类的公共路径 + 通用分组名），
  截完换回来。
- `screenshot-tabs.ps1` **默认只截顶部横幅**（标签栏 + 地址栏 + 命令栏），
  因为资源管理器左侧导航窗格会显示个人 OneDrive 目录树——
  整窗截图只许私用（`-FullWindow`），不许进 README。
- 该脚本会自己启动应用、点「启动」、等标签全部导航完成后截图，
  并关闭它打开的资源管理器窗口，不留残局。

## 备注

- 脚本里只能写 ASCII（PowerShell 5.1 按 ANSI 读 `.ps1`）
- 两张图的边缘都做过 2-3px 裁剪：DWM 圆角会让窗口截图带上背后窗口的残影
