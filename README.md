# agy-auth

[![Release](https://img.shields.io/github/v/release/unisong/agy-auth?label=release)](https://github.com/unisong/agy-auth/releases)
[![license](https://img.shields.io/github/license/unisong/agy-auth)](LICENSE)

> **版本与维护说明**：本仓库源自上游 [fikrilal/agy-auth](https://github.com/fikrilal/agy-auth)（基线 `v0.5.3`），现已转为**个人独立维护项目**，并自 **`v1.0.0`** 起采用独立版本号体系持续迭代，不再与上游版本绑定。

`agy-auth` 是面向 [Google Antigravity CLI](https://antigravity.google/docs/cli/overview) (`agy`) 与 Antigravity Desktop 客户端的多账号切换与额度监控工具，同时提供 CLI 与原生 Windows 中文桌面端（`AgyAuthManager`），支持在 Google 订阅账号与 Google Cloud 按量计费配置之间一键安全切换，并直观查看订阅 5h/周限额与 Cloud 赠金消耗。

![Interactive Account Switcher](assets/demo-switch.png)

## Highlights

- **Windows 中文桌面管理器（[详细说明](windows/README.md)）**：原生 `.NET 4.8` WPF 界面、无控制台启动器、系统托盘快速切号、内置在线检查更新（SHA-256 校验与无感自动安装）及低内存驻留。
- **订阅账号 5h & 周限额监控**：账号列表、顶部当前凭据条与托盘右键菜单实时展示 5 小时限额、7 日周限额及重置倒计时，点击可查看各模型组明细。
- **Google Cloud 赠金与 BigQuery 账单同步**：支持 `agy-auth billing --json` 自动拉取结算账号、预算告警与 BigQuery 每日消费趋势，并支持实时余额校准与延迟期零重复累计交接。
- **Windows 系统代理自适应**：自动读取 Windows 系统代理设置，桌面快捷方式或托盘启动无需手动配置代理环境变量。
- **完整 CLI 能力**：支持按编号、别名、邮箱或项目 ID 切换 CLI / Desktop 凭据、`agy-auth usage --all --consumer`、`agy-auth rotate`、加密账号快照与自动备份。

## Install

### Windows 桌面端（推荐）

直接前往 [GitHub Releases](https://github.com/unisong/agy-auth/releases) 下载最新 **`agy-auth-windows-x64-v*.zip`** 便携包解压即可使用，或参考 [Windows 中文账号管理说明](windows/README.md) 从源码本地编译安装。

### 从源码构建 CLI

```shell
go build -o bin/agy-auth ./cmd/agy-auth
./bin/agy-auth version
```

## Quick start

```shell
# Add an account directly through Google OAuth.
agy-auth login --alias personal

# Already signed in with agy? Save that account instead:
# agy-auth add --alias personal

# Add a second account.
agy-auth login --gcp --project my-gcp-project --region global --alias work

# Inspect and switch.
agy-auth list
agy-auth switch work

# Toggle back to the previous account.
agy-auth switch -
```

After switching, restart `agy` and Antigravity Desktop. A running session keeps the old credential and install id in memory. `agy-auth switch` updates the CLI credential and the Desktop profile by default. Pass `--target=cli` or `--target=desktop` to switch one of them. Use `--relaunch` to restart Desktop automatically.

## Commands

| Command | Description |
|---------|-------------|
| `agy-auth list [--all] [--active] [--no-sync] [--no-usage] [--live]` | List accounts, plan, and quota |
| `agy-auth add [--alias <alias>] [--gcp --project <id> [--region <region>]] [--target all\|cli\|desktop]` | Save the account signed in to agy or Desktop |
| `agy-auth login [--alias <alias>] [--gcp --project <id> [--region <region>]] [--no-browser] [--via-agy] [--relaunch]` | Add an account through Google OAuth |
| `agy-auth switch [<query>\|-] [--live] [--target all\|cli\|desktop] [--relaunch]` | Switch interactively, by query, or to the previous account |
| `agy-auth rotate [--target all\|cli\|desktop] [--relaunch] [--force]` | Automatically switch to an account with remaining quota |
| `agy-auth remove [<query>...] [--all] [--logout] [--yes] [--live]` | Remove stored accounts |
| `agy-auth alias set <query> <alias>` | Set an alias |
| `agy-auth alias clear <query>` | Clear an alias |
| `agy-auth alias list` | List aliases |
| `agy-auth current` | Print the live agy account |
| `agy-auth status` | Show storage paths and credential health |
| `agy-auth usage [<query>] [--all]` | Show or compare quota groups |
| `agy-auth config live [--interval <seconds>]` | Show or set the live refresh interval |
| `agy-auth import <file-or-dir> [--alias <alias>] [--gcp --project <id> [--region <region>]] [--activate]` | Import credential JSON |
| `agy-auth import --purge` | Rebuild the registry from stored snapshots |
| `agy-auth export [--dir <directory>] [<query>...]` | Export credentials |
| `agy-auth path` | Print storage locations |
| `agy-auth clean [--dry-run]` | Prune old backups and orphan snapshots |
| `agy-auth version [--check]` | Print the version; `--check` queries the latest release |

Queries match row number, account ID, alias, email, GCP project ID, or account ID prefix.

Global options: `--json` for machine-readable output and `--no-color` to disable colors. See the [user guide](docs/user-guide.md#json-output) for JSON details.

## Quota and live views

`agy-auth list` shows the current plan and the limiting 5-hour/weekly quota groups, including reset times. `agy-auth list --all` (or `agy-auth usage --all`) shows every group for every stored account:

![Quota Groups Comparison](assets/demo-usage.png)

```shell
agy-auth usage --all
```

For an interactive view:

```shell
agy-auth list --live
agy-auth switch --live
agy-auth remove --live
```

In `switch --live`, pressing Enter switches and keeps the view open. The view can also switch automatically when a quota group is exhausted. See the [user guide](docs/user-guide.md#quota-and-live-views) for keys and details.

## Updates

`agy-auth` checks the latest npm release at most once every 24 hours. On an interactive terminal it offers to update in place; otherwise it prints the update command. Run:

```shell
agy-auth version --check
```

to check immediately. Disable automatic checks with `AGY_AUTH_NO_UPDATE_CHECK=1`. npm installs update through npm; standalone binaries verify the release checksum before replacing themselves.

## Storage and safety

`agy-auth` uses the same credential storage as `agy` (OS keyring with a file fallback). Account snapshots and active-credential backups are encrypted with AES-256-GCM. `agy-auth path` prints the storage locations.

> Back up `~/.config/agy-auth/encryption.key` separately. Without it, encrypted snapshots cannot be recovered. Exported credentials are plaintext; delete them after use.

See [Security](SECURITY.md) and the [user guide](docs/user-guide.md#storage-and-switching) for the trust model and recovery details.

## Requirements

- Antigravity CLI (`agy`) for command-line use. `agy-auth login` discovers the OAuth client from the installed CLI. Signing in to `agy` first is only needed for `agy-auth add` and for running `agy` after a switch.
- Antigravity Desktop is optional. When it is installed, `add` and `switch` snapshot and restore its profile. The default target is both CLI and Desktop.
- Linux, macOS, or Windows. Linux uses a Secret Service provider when available and otherwise falls back to file storage.
- Node.js 18+ for the npm package. The package bundles prebuilt binaries, so no Go toolchain is required.

## Learn more

- [User guide](docs/user-guide.md) — storage, quota, OAuth, JSON, environment variables
- [Security](SECURITY.md) — credential handling and reporting
- [Internals](docs/internals.md) — implementation details
- [Contributing](CONTRIBUTING.md) and [Development](docs/development.md) — building and testing
- [Release process](docs/release.md) and [Changelog](CHANGELOG.md)
- [Documentation index](docs/README.md)

## Disclaimer

This project is not affiliated with Google. Use it at your own risk. The default OAuth login uses the same public client as Antigravity CLI; review Google's terms and your account policies before using it with a work or enterprise account.
