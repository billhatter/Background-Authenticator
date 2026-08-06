param(
    [string]$InstallRoot = "$env:LOCALAPPDATA\Programs\BackgroundAuthenticator"
)

$ErrorActionPreference = "Stop"

$startupShortcutPath = Join-Path $env:APPDATA "Microsoft\Windows\Start Menu\Programs\Startup\Background Authenticator.lnk"

Get-Process -Name "BackgroundAuthenticator.Tray" -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue

if (Test-Path $startupShortcutPath) {
    Remove-Item $startupShortcutPath -Force
}

if (Test-Path $InstallRoot) {
    Remove-Item $InstallRoot -Recurse -Force
}

Write-Host "Background Authenticator has been uninstalled."
