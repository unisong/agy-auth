# Windows wrapper

- UI code lives in `agy-auth/` (`AgyAuthManager.cs` -> `bin/AgyAuthManager.exe`, built by `Build-Manager.ps1`, loading `ui/*.xaml` and `ui/assets/`); `launcher/` contains the Windows GUI-subsystem launcher. Keep user state, account storage, settings, screenshots, generated shortcuts, caches and binaries ignored.
- Preserve UTF-8 BOM for PowerShell scripts containing Chinese and ASCII/CRLF for `.cmd` wrappers.
- Credentials are handled by the Go CLI. New OAuth uses isolated temporary file storage, verifies the expected email and imports without activation. Never read browser cookies or use live account switches in tests.
- One-click shortcuts target the launcher (with custom icon `agy-auth/ui/assets/agy-auth.ico`), not PowerShell. Keep `CreateNoWindow=true` for PowerShell tasks and detached GUI launch (`UseShellExecute=true`) for `AgyAuthManager.exe`; manual `.ps1` use remains available.
- Parent-process completion must not wait indefinitely for pipe EOF inherited by a daemon. Run `launcher/Verify-ProcessCompletion.cs` after changing capture or completion handling.
- UI self-tests use fictional accounts; placement tests use a temporary file. Never overwrite real `ui-state.json` or `settings.json` during tests.
- Saved-profile deletion requires a cancel-default confirmation and an exact stored ID; never pass `--logout` or `--all`. Test deletion only with isolated fake credentials, including same-email profiles and retained live credentials.
- Close-to-tray preference is optional (`settings.json` -> `minimizeToTray`), uses native Win32 `Shell_NotifyIconW` with `ui/assets/agy-auth-tray.ico`, supports single-instance window activation, and trims working set on idle/hide.
- `Update-AgyAuth.ps1` calls `Sync-Deployment.ps1` after Go verification succeeds to sync `agy-auth/` and `launcher/` sources, assets, and scripts into split deployments, rebuild `AgyAuthManager.exe` and `AntigravityLauncher.exe` (safely renaming running executables aside), run `-SelfTest`, and refresh shortcut icons without touching `private/`, `ui-state.json`, or existing paths in `settings.json`.
- For verification instructions see [README](README.md). Keep fork updates fast-forward-only and refuse dirty tracked source.
