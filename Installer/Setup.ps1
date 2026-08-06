param(
    [string]$InstallRoot = "$env:LOCALAPPDATA\Programs\BackgroundAuthenticator"
)

$ErrorActionPreference = "Stop"

$bundleRoot = Split-Path -Parent $PSCommandPath
$payloadCandidates = @(
    (Join-Path $bundleRoot "payload"),
    (Join-Path (Split-Path -Parent $bundleRoot) "artifacts\publish\win-x64")
)

$payloadDir = $null
foreach ($candidate in $payloadCandidates) {
    if (Test-Path (Join-Path $candidate "BackgroundAuthenticator.Tray.exe")) {
        $payloadDir = $candidate
        break
    }
}

$startupShortcutPath = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\Startup\Background Authenticator.lnk"
$appExePath = Join-Path $InstallRoot "BackgroundAuthenticator.Tray.exe"
$appSettingsPath = Join-Path $InstallRoot "appsettings.json"
$tempConfigPath = Join-Path $env:TEMP "BackgroundAuthenticator.appsettings.backup.json"

if ($null -eq $payloadDir) {
    $searched = ($payloadCandidates -join ", ")
    throw "Payload folder not found. Searched: $searched. Script location: $bundleRoot. If you are installing from the distributable zip, extract it first and run Setup.cmd from the extracted folder."
}

if (-not (Test-Path $InstallRoot)) {
    New-Item -ItemType Directory -Path $InstallRoot -Force | Out-Null
}

if (Test-Path $appSettingsPath) {
    Copy-Item $appSettingsPath $tempConfigPath -Force
}

Copy-Item (Join-Path $payloadDir "*") $InstallRoot -Recurse -Force

if (Test-Path $tempConfigPath) {
    Copy-Item $tempConfigPath $appSettingsPath -Force
    Remove-Item $tempConfigPath -Force
}

Copy-Item (Join-Path $bundleRoot "Uninstall.ps1") (Join-Path $InstallRoot "Uninstall.ps1") -Force

$wshShell = New-Object -ComObject WScript.Shell
$shortcut = $wshShell.CreateShortcut($startupShortcutPath)
$shortcut.TargetPath = $appExePath
$shortcut.WorkingDirectory = $InstallRoot
$shortcut.IconLocation = "$appExePath,0"
$shortcut.Save()

Write-Host "Installed to: $InstallRoot"
Write-Host "Startup shortcut: $startupShortcutPath"

Start-Process -FilePath $appExePath
Write-Host "Background Authenticator started."
