# Sync Windows GUI, icons and launcher in Update-AgyAuth.ps1

Status: completed. Owner: unisong. Date: 2026-11-29.

Split deployments store the Git repository under `source/` while running scripts, XAML views, icons, `bin/AgyAuthManager.exe` and `../launcher/AntigravityLauncher.exe` outside `source/`. Previously `Update-AgyAuth.ps1` only fast-forwarded `source/` and rebuilt `bin/agy-auth.exe`, leaving outer deployments stuck on older PowerShell UI and launcher binaries.

Add `windows/Sync-Deployment.ps1` (auto-detecting nested `source/` split deployments or accepting `-DeployRoot`) and invoke it from `Update-AgyAuth.ps1` after Go checks, build and isolated deployment verification pass. Upgrade `Build-Manager.ps1` and `Build-Launcher.ps1` to stage `.next.exe`, safely rename running `.exe` binaries aside (`*.old.<id>.exe`), swap into place, and clean stale `.old.*.exe` files on subsequent builds so self-updating `AntigravityLauncher.exe` while the update window is open succeeds cleanly. Non-destructively ensure `minimizeToTray` defaults in `settings.json`, run `Account-Manager.ps1 -SelfTest`, and update matching `.lnk` shortcut icons (including Desktop shortcuts targeting this launcher).

Verify by running `Sync-Deployment.ps1` against the real split deployment and an isolated mock split deployment (including a live-locked `.exe` rename-aside test), `windows/Verify.ps1`, and repository harness checks (`lint`, `secrets`, `docs`, `contracts`, `commit-msg`, `go vet`, `go build`). No real account switch, deletion or OAuth was performed.
