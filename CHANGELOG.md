# Changelog

## 1.2.10 - 2026-08-05
- Added `WorkspacePath` setting and tray menu action (`Set Workspace Path...`) so `tf.exe` keep-alive can run from a mapped TFVC workspace directory.
- Improved handling for `tf.exe` exit code 100 (`Unable to determine the source control server`) by running checks in workspace context and attempting collection discovery via `tf workspaces /format:detailed`.
- Retained strict preauth behavior while adding resilient discovery paths for environments where collection URL inference is unavailable.

## 1.2.9 - 2026-08-05
- Added tray status line for current authentication path (`Auth mode`) to clarify whether workspace preauth or collection fallback is being used.
- Added `Last successful auth` tray status line that persists for the current run and updates only on successful authentication checks.
- Added selectable keep-alive interval options in tray menu with allowed increments: 5, 10, 15, 30, 45, and 60 minutes.
- Replaced `IntervalSeconds` with `IntervalMinutes` in settings and normalized invalid values to the nearest supported interval.

## 1.2.8 - 2026-08-05
- Made `CollectionUrl` optional: `tf dir $/` now first tries to use an existing TFVC workspace without requiring an explicit collection URL.
- Added fallback mechanism: if the workspace-local attempt fails and a `CollectionUrl` is configured, the app retries with the explicit collection URL.
- Updated `KeepAliveResult` to accept a nullable `Uri` endpoint to support workspace-local operations without a configured collection.
- Simplified tray UI by removing the "waiting for endpoint" state; the service now attempts authentication even without a configured collection URL.
- Added `UseCollectionFallbackWhenWorkspaceFails` setting (default `false`) so strict preauth mode stays on `tf.exe` workspace auth and does not automatically switch to HTTPS collection fallback.

## 1.2.7 - 2026-07-20
- Added a tray menu action (`Set Endpoint URL...`) so the Azure DevOps/TFS collection URL can be configured interactively when auto-discovery is unavailable.
- Added persisted settings storage (`appsettings.json`) save support and runtime reload path after endpoint updates.
- Improved first-run usability for environments where Visual Studio Team Foundation cache files are not present.

## 1.2.6 - 2026-07-20
- Fixed tray startup behavior so the app stays running even when Azure DevOps/TFS endpoint discovery fails.
- Added lazy keep-alive service initialization and status messaging (`Status: waiting for endpoint`) instead of terminating the process.
- Switched change tracking to the repository root changelog (`CHANGELOG.md`) for this workspace.

## 1.2.5 - 2026-07-20
- Updated `Installer/Setup.ps1` to use script-path based resolution (`$PSCommandPath`) so installer execution is robust when extracted and run from arbitrary folders.
- Improved installer payload error diagnostics to include the script location and searched candidate paths.

## 1.2.4 - 2026-07-20
- Added an installer pipeline in `Installer/Create-Installer.ps1` that publishes a self-contained single-file app and packages it into a distributable zip.
- Added `Installer/Setup.ps1` and `Installer/Setup.cmd` to install the app to `%LOCALAPPDATA%\\Programs\\BackgroundAuthenticator`, preserve existing configuration, and register startup launch.
- Added `Installer/Uninstall.ps1` for clean removal of app files and startup shortcut.
- Added installer build and usage documentation to `README.md`.
- Bumped application version to `1.2.4`.

## 1.2.3 - 2026-07-20
- Added a Windows tray-based background authenticator app (`BackgroundAuthenticator.Tray`) that periodically sends a keep-alive request to Azure DevOps/TFS.
- Implemented Visual Studio TFVC endpoint auto-discovery by scanning local Team Foundation cache files when no endpoint is explicitly configured.
- Configured keep-alive HTTP calls to use default Windows credentials (matching common Visual Studio integrated-auth behavior) with optional PAT via environment variable.
- Added tray menu commands for manual keep-alive, status visibility, log folder access, and graceful shutdown.
- Added `appsettings.json` support and project packaging so runtime configuration is copied to output.
- Bumped application version to `1.2.3`.