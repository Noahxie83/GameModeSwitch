# GameModeSwitch · 游戏模式开关

一个轻量、透明、可恢复的 Windows 桌面小工具：一键正规退出已识别的远程控制 / 代理客户端，临时关闭当前用户（HKCU）系统代理，并可按需临时停启白名单内的串流 / 键鼠共享 / 组网服务（`SunshineService`、`Deskflow`、`Tailscale`），游戏结束后一键恢复原状。

零第三方依赖，仅使用 Windows 自带的 `.NET Framework 4.x` 编译器（`csc.exe`）构建，单文件约 126 KB，界面清爽、无黑框。

## 功能特性

- **自动识别，免繁琐配置**：启动仅执行只读扫描，自动列出当前开启的 Windows 系统代理以及正在运行的内置远程/代理软件与白名单服务，默认开启切换开关；想临时保留某项直接关闭对应开关（偏好自动保存到本地 `auto-config.json`）。
- **自定义软件支持**：点击 **`+ 添加`** 可从当前可见窗口程序中搜索并加入（自动过滤 Windows 系统目录）。
- **可靠可恢复的状态机**：
  - 修改首个代理注册表值或停止服务前，先原子写入原始状态、精确 `RegistryValueKind`、PID 启动时间校验（`startTimeUtcTicks`）和 `restorePending` 标记到 `state\backup-latest.json`。
  - 若存在未恢复或无法读取的备份，自动禁用切换按钮，绝不覆盖旧备份。
  - 支持幂等断点重试恢复：已完成项自动跳过；已在运行的服务/软件不重复启动。
- **独立 UAC 最小提权**：主界面始终以普通权限运行，只有实际需要临时 `Stop()` / `Start()` `SunshineService`、`Deskflow` 或 `Tailscale` 时才拉起受限子命令 `--service-op` 请求一次 Windows UAC 确认（取消授权安全跳过，结果文件限定在 `state\service-op-*.json`）。
- **简洁清爽的原生 WinForms UI**：自定义圆角卡片、平滑拨动开关、状态胶囊、分段视图（`已检测` / `全部支持`）、可折叠操作记录、自绘确认对话框（默认焦点在“取消”，回车与 `Esc` 均取消）及 DPI 缩放适配。

## 安全边界

本工具仅做用户主动确认的普通应用与系统代理管理：

- 仅调用 `CloseMainWindow()` 正规关闭主窗口，**绝不强杀进程**（无主窗口/驻留托盘或超时的进程会保留运行并在报告中提示）。
- **绝不修改 Windows 服务启动类型**，仅允许临时 `Stop()` / `Start()` 硬编码白名单中的 `SunshineService`、`Deskflow` 与 `Tailscale` 三项服务。
- **不采集、不落盘进程 `CommandLine`**（仅通过 `QueryFullProcessImageName` / `MainModule.FileName` 读取可执行文件路径）。
- **不涉及**反作弊检测/规避、隐藏进程、无差别杀后台、驱动、防火墙、安全服务、WinHTTP 或系统日志操作。

## 内置识别范围

- **远程控制 / 串流 / 键鼠共享**：ToDesk、向日葵 (Sunlogin)、TeamViewer、AnyDesk、RustDesk、Parsec、RayLink、UU远程 (GameViewer)、VNC Viewer、NoMachine、Splashtop、Sunshine（含 `sunshine-gui`）、Deskflow
- **代理客户端**：Clash Verge（含 Rev / 常见别名）、Clash for Windows、FlClash、Clash Nyanpasu、Clash Mi、Mihomo Party、v2rayN、v2rayW、Shadowsocks、ShadowsocksR、NekoBox、NekoRay、Karing、Hiddify、sing-box、Qv2ray、Proxifier、Netch、SSTap
- **系统代理**：当前用户 `HKCU\Software\Microsoft\Windows\CurrentVersion\Internet Settings`（`ProxyEnable`、`ProxyServer`、`ProxyOverride`、`AutoConfigURL`）
- **白名单 Windows 服务（可选临时停/启，不改启动类型）**：`SunshineService`、`Deskflow`、`Tailscale`（停止 `Tailscale` 会断开所有组网/SSH/配对连接，确认弹窗会单独提醒）

## 使用方法

1. 从 [Releases](../../releases) 下载 `GameModeSwitch.exe`（或按下方说明自行编译），放在一个独立文件夹内运行。
2. 双击启动 `GameModeSwitch.exe`（建议把快捷方式放进开始菜单程序目录 `%APPDATA%\Microsoft\Windows\Start Menu\Programs` 以便随时检索打开）。
3. 在 **`已检测`** 页签确认自动识别到的项目（想保留某项可直接关闭其开关）。
4. 点击 **`进入游戏模式`**，核对确认对话框中的每一项与断连提醒后点击执行。
5. 游戏结束后点击 **`一键恢复原状`**，自动恢复系统代理原值、重启临时停止的服务并重新打开由本工具正规退出的窗口程序。

> **关于 TUN 模式、`v2rayN` 与 `sunshine-gui` 托盘**：对于以管理员身份运行的 `v2rayN`，进入游戏模式时会与白名单服务合并弹出一次 UAC 确认，仅向 `v2rayN` 自身窗口发送 `WM_QUERYENDSESSION` + `WM_ENDSESSION` 触发其内置 `Current_SessionEnding → AppExitAsync` 正常退出流程，自动清理代理与 TUN 核心（如 `sing-box`），**绝不强杀、绝不使用系统广播**；若 `v2rayN` 原先为管理员运行，恢复时会按原权限重新拉起。对于 `sunshine-gui.exe` 纯托盘壳，会向其自身的 Tauri 窗口/事件循环线程发送 `WM_CLOSE` / `WM_QUIT` 正常退出（不强杀，不碰 `Sunshine.exe` 或 `sunshinesvc.exe`）。其他代理客户端的 TUN 开关本工具不会直接修改。

## 从源码编译

需要 Windows 10 / 11（内置 `.NET Framework 4.x`，无需安装 Visual Studio 或 NuGet 包）：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\src\build.ps1
```

脚本仅调用 `csc.exe`（C# 5 模式）在仓库根目录生成 `GameModeSwitch.exe`（内嵌 `src\GameModeSwitch.ico`），不会自动启动程序或修改系统设置。

## 目录结构

```text
src/
  Program.cs               入口、DPI 感知、单实例锁及受限 --service-op 子命令
  Models.cs                配置、扫描结果与恢复状态模型
  NativeMethods.cs         WinINet 刷新与安全路径查询 P/Invoke
  JsonHelper.cs            严格 JSON 解析与原子文件写入
  Storage.cs               auto-config.json 与 backup-latest.json 持久化校验
  SafeCatalog.cs           内置合法远程/代理软件白名单
  SafeServiceController.cs 严格两项服务（SunshineService / Deskflow）的临时停启控制器
  ProxyController.cs       HKCU 系统代理快照与精确值类型恢复
  ProcessScanner.cs        交互式会话进程扫描、PID 复用校验与正规关闭
  SwitchEngine.cs          切换/恢复状态机与报告生成
  UiTheme.cs               浅色视觉主题与 DPI 缩放绘制工具
  UiControls.cs            双缓冲自绘控件
  UiDialogs.cs             确认框、提示框与带搜索的软件选择器
  MainForm.cs              主窗口编排
  BACKEND_API.md           前后端交互契约说明
  build.ps1                使用系统自带 csc.exe 的构建脚本
  GameModeSwitch.ico       多尺寸应用图标（16 / 32 / 48 / 64 / 256）
RECOVERY.zh-CN.md          本地手动恢复说明
```

## 恢复与排查

如果遇到异常或需要手动恢复系统代理/服务/软件，请查看 [RECOVERY.zh-CN.md](./RECOVERY.zh-CN.md)。运行生成的备份与报告位于程序同目录的 `state\` 下（已被 `.gitignore` 忽略，请勿分享给他人，其中可能包含本地路径与代理地址）。

## License

[MIT](./LICENSE)
