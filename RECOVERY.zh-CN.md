# 本地手动恢复说明

如果自动恢复未能完成（例如某个程序无主窗口未退出、需要手动启动，或系统代理/服务状态与预期不一致），请按以下步骤手动恢复。

## 1. 查看保存的原始状态

本工具会在每次实际修改前，将原始状态与待恢复标记保存到程序同目录的 `state\` 文件夹：

- 最新快照：`state\backup-latest.json`
- 历史快照：`state\backup-YYYYMMDD-HHMMSS-*.json`
- 最近切换报告：`state\last-report.txt` / `state\last-report.json`
- 最近恢复报告：`state\last-restore-report.txt` / `state\last-restore-report.json`

用记事本打开 `state\backup-latest.json`，即可看到修改前保存的：

- `systemProxy.before.values`：`ProxyEnable`、`ProxyServer`、`ProxyOverride`、`AutoConfigURL` 的是否存在标记（`exists`）、注册表值类型（`kind`）和原始值（`value`）。
- `apps`：已识别的白名单应用名称、进程名、`executablePath`（程序路径）和关闭/恢复结果（本工具**不采集、不保存**进程 `commandLine`）。
- `services`：被临时停止的白名单服务（`SunshineService` / `Deskflow` / `Tailscale`）及停/启结果。

> 若 `state\backup-latest.json` 损坏或无法读取，程序会阻止新的切换操作以避免覆盖原始状态；请先手动备份该文件，按下面步骤恢复完代理与服务后再移走或删除损坏文件。

## 2. 手动恢复 Windows 系统代理

1. 按 `Win + I` 打开 Windows **设置**。
2. 进入 **网络和 Internet** -> **代理**。
3. **手动代理设置** -> **使用代理服务器**：
   - 若 `ProxyEnable.value` 原值为 `1`，重新开启，并按 `ProxyServer.value` 和 `ProxyOverride.value` 填回。
   - 若 `ProxyEnable.value` 原值为 `0`，保持关闭。
4. **自动代理设置** -> **使用设置脚本**：
   - 若 `AutoConfigURL.exists` 为 `true` 且有值，重新开启并填回 `AutoConfigURL.value`。
5. 若修改后浏览器仍未生效，关闭并重新打开浏览器或相关应用即可。

## 3. 手动恢复 Sunshine / Deskflow / Tailscale 服务

1. 按 `Win + R` 输入 `services.msc` 回车，打开 Windows **服务** 管理器。
2. 找到 **`Sunshine Service`**（服务名 `SunshineService`）、**`Deskflow`** 或 **`Tailscale`**，若状态不是“正在运行”，右键选择 **启动**。
3. 本工具不会修改服务启动类型，原有 `Automatic` / `Manual` 设置会保持不变。

## 4. 手动恢复普通软件

1. 对照 `state\backup-latest.json` 中 `closeResult` 为 `ClosedGracefully` 的条目，找到其 `executablePath`。
2. 从开始菜单、快捷方式或该路径重新启动软件。
3. 远程或代理软件启动后，确认连接与模式开关恢复正常。

## 5. 常见问题

- **为什么托盘里的软件没有退出？**
  本工具仅使用正规关闭主窗口（`CloseMainWindow`），绝不强制杀进程。缩在系统托盘、无主窗口或超时未响应的应用会保留运行，需要彻底退出时请右键托盘图标手动退出。
- **为什么停止/恢复服务会弹 UAC？**
  主程序以普通权限运行；仅在需要临时 `Stop()` / `Start()` 硬编码白名单中的 `SunshineService`、`Deskflow` 或 `Tailscale` 时，才会通过 Windows UAC 申请一次管理员授权。取消授权会跳过该服务且保持其运行。
- **本工具会改动安全软件、驱动或反作弊组件吗？**
  不会。本工具从不触碰任何安全服务、反作弊组件、驱动程序、防火墙或系统日志。
