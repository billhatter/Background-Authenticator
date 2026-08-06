# Background Authenticator

A Windows system-tray app that periodically runs a silent `tf.exe dir` authentication check against an Azure DevOps Server / TFS / Azure DevOps collection.

## What It Uses
- Endpoint: Uses an existing TFVC workspace configuration if available. Optionally reads `CollectionUrl` from `BackgroundAuthenticator.Tray/appsettings.json`, or auto-discovers a likely TFVC collection URL from Visual Studio Team Foundation cache files under `%LOCALAPPDATA%`.
- Authentication: Runs `tf.exe dir $/` (with optional `/collection:<URL>`) in the background with no console window. `tf.exe` uses the credentials already configured for Visual Studio/TFVC.
- `tf.exe`: Automatically locates common Visual Studio 2017-2022 installations or an executable on `PATH`. Set `TfExePath` when it is installed elsewhere.

## Important
This app cannot override organization or company policies. If policy blocks or expires sessions, this app can only make periodic authenticated requests within those policy constraints.

## Configure
Edit `BackgroundAuthenticator.Tray/appsettings.json`:

```json
{
  "CollectionUrl": "",
  "UseVisualStudioEndpointDiscovery": true,
  "IntervalSeconds": 240,
  "RequestTimeoutSeconds": 20,
  "TfExePath": ""
}
```

- `CollectionUrl` (optional): The Azure DevOps collection URL (e.g., `https://your-server/tfs/DefaultCollection`). Leave blank to use an existing TFVC workspace.
- `UseVisualStudioEndpointDiscovery` (default: `true`): If `CollectionUrl` is blank, auto-discover from Visual Studio cache.
- `IntervalSeconds` (default: `240`): Check interval in seconds.
- `RequestTimeoutSeconds` (default: `20`): Timeout for each `tf.exe` call.
- `TfExePath` (optional): Full path to `tf.exe` if it is installed in a non-standard location.

## Build
```powershell
dotnet build .\BackgroundAuthenticator.slnx
```

## Create Installer Bundle
```powershell
powershell -ExecutionPolicy Bypass -File .\Installer\Create-Installer.ps1
```

Output zip:
- `artifacts\BackgroundAuthenticator-Installer-<version>.zip`

The installer bundle contains:
- `Setup.cmd` (double-click install entrypoint)
- `Setup.ps1`
- `Uninstall.ps1`
- `payload\` (published app)

Install behavior:
- Copies the app to `%LOCALAPPDATA%\Programs\BackgroundAuthenticator`
- Preserves existing `appsettings.json` on upgrades
- Creates a Startup shortcut so the tray app launches at sign-in

## Run
```powershell
dotnet run --project .\BackgroundAuthenticator.Tray\BackgroundAuthenticator.Tray.csproj
```

After launch, look for the shield icon in the system tray.
- `Run Keep-Alive Now`: immediate probe request.
- `Open Log Folder`: opens `%LOCALAPPDATA%\BackgroundAuthenticator`.
- `Exit`: closes the tray app.

## Log File
- Path: `%LOCALAPPDATA%\BackgroundAuthenticator\keepalive.log`
- Format: UTC timestamp, success flag, status code, endpoint, message
