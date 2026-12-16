# Windows 中文账号管理

此目录保存本项目的中文 WPF 桌面账号管理器（原生编译宿主 `AgyAuthManager.exe` + `ui/*.xaml`）以及无控制台启动器的源码。本项目源自上游 `fikrilal/agy-auth`（`v0.5.3`），现已转为个人独立维护并自 **`v1.0.0`** 基线开始独立迭代，通过 [GitHub Releases](https://github.com/unisong/agy-auth/releases) 发布源码与 Windows x64 便携包；不修改官方 Antigravity 客户端，也不发布 npm 包。

## 功能

- 显示当前本机凭据、订阅 / Cloud 模式、项目、地区、当前工具版本号、**主界面内置在线检查更新（SHA-256 校验与自动无感安装）**及 GitHub 仓库直达入口；支持按模式筛选（全部 / 订阅 / Cloud）、右键快捷菜单、添加、保存、改别名、删除配置、切换账号与生成单账号快捷方式。
- **订阅账号 5h 与周限额监控**：在主界面顶部当前凭据卡片、每个订阅账号行内以及系统托盘右键菜单直接显示剩余 `5h 限额` 与 `周限额` 百分比、迷你进度条和重置倒计时；通过 `agy-auth usage --all --consumer --json` 后台并发同步并本地缓存至 `private/subscription-quotas.json`，支持点击行内限额入口或底部“限额详情”查看各模型组（`Gemini Models`、`Claude and GPT models` 等）的独立限额与精确重置时间。
- **Cloud 赠金余额与历史消耗监控**：支持为每个 Cloud（GCP 按量计费）配置查看剩余赠金、已消耗占比、近 7 日日均消耗与预计可用天数、近 14 日消耗柱状图、服务消耗分布及明细流水；提供“混合模式”——通过新增的只读命令 `agy-auth billing --json` 直接复用本机已加密 GCP 凭据查询 Google Cloud Billing / 预算告警与 BigQuery 账单导出（自动扫描或手动指定数据集），同时支持本地赠金额度设置、到期日、预警阈值（默认 80%）与余额快速校准，未开启 BigQuery 导出前立即可用，开启后自动同步每日官方数据。
- 原生编译的 `.NET Framework 4.8` WPF 宿主（`bin/AgyAuthManager.exe`），不再驻留 PowerShell 与启动器进程；使用软件渲染与空闲/托盘工作集裁剪显著降低内存占用，并支持单实例唤醒。
- 专属多分辨率应用图标（`ui/assets/agy-auth.ico`）与高对比度托盘图标（`ui/assets/agy-auth-tray.ico`），注册独立 `AppUserModelID`，消除任务栏 PowerShell 图标。
- 支持可选的 **关闭时缩小到系统托盘**（主界面右上角开关与托盘右键菜单双向同步，持久化于 `settings.json` 的 `minimizeToTray`）；托盘支持单击恢复窗口、右键一键切换账号、切回上个账号与彻底退出。
- 高 DPI 清晰字体、DWM 沉浸式标题栏、异步后台操作不阻塞界面，以及窗口大小 / 位置 / 最大化状态记忆。
- 一键入口使用 GUI 子系统启动器，避免额外的 Windows Terminal 窗口；更新结果窗口根据脚本退出码结束等待，常驻后代继承日志管道不会让“执行中”永久卡住。

## 从源码安装

需要 Windows 10/11 x64、Windows PowerShell 5.1、.NET Framework 4.8、Git、Go 1.24 或更新版本、Antigravity Desktop 和官方 `agy` CLI。GUI 本身不依赖 Node.js。

在仓库根目录的 PowerShell 中运行一次，将示例路径替换为实际安装路径：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\windows\Setup.ps1 `
  -AgyBinary 'C:\path\to\agy.exe' `
  -DesktopBinary 'C:\path\to\Antigravity.exe'
```

若 Go 不在 PATH，可追加 `-GoBinary 'C:\path\to\go.exe'`。Setup 在本机编译 Go CLI、原生 WPF 管理器和带专属图标的启动器，执行假凭据隔离验收，建立仅当前 Windows 用户和 SYSTEM 可访问的 `private/`，并生成 `windows/agy-auth/Account Manager.lnk` 与 `Update Tool.lnk`。已有 `settings.json` 不覆盖。后续直接双击快捷方式，可复制到桌面；旧 `.cmd` 入口也保留兼容，但可能短暂闪过命令行窗口。

关闭账号管理器后可重新运行 Setup 构建源码更新。首次 Setup 是手动命令；日常启动和更新走无控制台入口。

## 账号与计费

点击“添加账号”，填写预期邮箱与配置别名，在 Edge 手动选择相同邮箱并授权，将授权码粘贴回窗口。新增授权先进入隔离临时文件存储，校验邮箱后导入，**不自动激活**。已有登录使用 `add --target=cli` 保存。

点击“切换并启动”才会关闭并重新打开 Antigravity，同时同步 CLI 与桌面凭据；先保存进行中的工作。模式标签仅展示本机配置，不证明服务器登录成功或 Google Cloud 赠金可抵扣。

默认别名示例为 `pro` 与 `cloud-credit`。如使用其他别名，在窗口里选择该配置并生成一键入口。没有启用自动轮换。

选中已保存的配置，点击“修改别名”。窗口预填原别名，保存后列表会刷新，不会切换账号。同邮箱的其他配置不受影响。别名支持中文，不可重名、使用空格或使用纯数字，最长 32 个 UTF-8 字节。通过“生成一键入口”创建的快捷方式按配置 ID 切换，改名后仍然有效；预置 `pro` / `cloud-credit` 入口按别名查找，改名后可用“生成一键入口”替代。

选择已保存的行，点击列表下方“删除配置”，核对邮箱、别名、模式及项目后确认。删除按精确配置 ID 执行，不会连带删除同邮箱的其他配置。默认按钮为“取消”。删除当前配置也不会退出客户端、注销 Google 账号或取消订阅；顶部继续显示当前登录，列表只显示剩余已保存配置。再次切换到已删配置需要重新保存或授权，旧的一键入口会失效。此操作不清理历史备份，不代表彻底擦除所有历史凭据。

## 文件与更新

- `agy-auth/AgyAuthManager.cs`、`agy-auth/Build-Manager.ps1`、`agy-auth/ui/`、PowerShell 脚本、`launcher/*.cs` 是可共享源码与图标资源。
- `agy-auth/settings.json` 是本机路径与托盘偏好配置，可参考 [模板](agy-auth/settings.example.json)。
- `agy-auth/private/` 是本机账号库和临时授权工作区；不要分享或上传。
- `agy-auth/ui-state.json` 是窗口布局，删除后恢复默认大小。自检使用临时布局文件。
- 编译产物、快捷方式、日志、自检截图、配置和账号文件都被本目录的 `.gitignore` 排除。

“更新工具”（`Update-AgyAuth.ps1`）仅快进 `unisong/agy-auth` 的 `main`，遇到本地源码改动则停止；通过静态检查、Go 编译与假凭据隔离验收后，会继续调用 `windows/Sync-Deployment.ps1` 自动将新版界面、图标、脚本与启动器同步到运行目录，重新编译 `bin/AgyAuthManager.exe` 与 `../launcher/AntigravityLauncher.exe`（支持在旧进程运行时安全重命名替换），运行界面 `-SelfTest` 并刷新快捷方式图标。源码更新不迁移已有账号库，不覆盖 `settings.json` 中的本机路径，也不改 `.gemini` 的个人汉化配置。

若既有分离式部署（外层运行目录 + 内嵌 `source/` 仓库）仍停留在未集成同步能力的旧版 `Update-AgyAuth.ps1`，在 `source/` 拉取最新 `main` 后，于部署根目录执行一次即可完成全量升级，此后均可通过“一键更新工具”自动完成全量同步：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\source\windows\Sync-Deployment.ps1
```

更新入口需要 PATH 中可用的 `go.exe`（或既有部署的 `agy-auth/toolchain/go/bin/go.exe`）。Setup 的 `-GoBinary` 参数只适用于本次构建，不修改系统 PATH。

共享启动器保留 `update-theme` / `check-theme` 路由，供原有并列部署的 `antigravity-cn/` 使用；汉化项目是独立项目，本仓库不包含它的源码或本机运行时。纯账号管理不需要该目录。

## 验证

完成 Setup 后运行：

```powershell
powershell.exe -NoProfile -ExecutionPolicy Bypass -File .\windows\Verify.ps1
```

该命令先构建原生管理器与启动器，再验证模拟账号 UI（包括模式筛选、改别名、删除取消/确认、关闭缩至托盘与内存裁剪）、窗口状态、文件后端假凭据切换及删除、无控制台启动，以及继承输出管道的后台进程继续存活时结果窗口是否正确完成。删除测试验证同邮箱配置隔离和当前凭据保留。不会发起真实 OAuth、删除或切换真实账号、远程更新。测试图片和结果文件不进入 Git。

另运行仓库标准 `go run ./cmd/harness verify --profile full`。上游已有部分测试依赖 Unix 权限、macOS 路径与终端颜色；Windows 上可能失败，不能把针对 GUI 的验证通过表述为整个上游套件通过。
