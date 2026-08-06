param(
    [string]$Runtime = "win-x64",
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$repoRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $repoRoot "BackgroundAuthenticator.Tray\BackgroundAuthenticator.Tray.csproj"

if (-not (Test-Path $projectPath)) {
    throw "Project file not found: $projectPath"
}

[xml]$projectXml = Get-Content -Path $projectPath
$version = $projectXml.Project.PropertyGroup.Version
if ([string]::IsNullOrWhiteSpace($version)) {
    $version = "0.0.0"
}

$publishDir = Join-Path $repoRoot "artifacts\publish\$Runtime"
$stagingDir = Join-Path $repoRoot "artifacts\installer\BackgroundAuthenticator-$version"
$payloadDir = Join-Path $stagingDir "payload"
$zipPath = Join-Path $repoRoot "artifacts\BackgroundAuthenticator-Installer-$version.zip"

if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
if (Test-Path $stagingDir) { Remove-Item $stagingDir -Recurse -Force }
if (Test-Path $zipPath) { Remove-Item $zipPath -Force }

Write-Host "Publishing app ($Configuration, $Runtime)..."
dotnet publish $projectPath -c $Configuration -r $Runtime --self-contained true -p:PublishSingleFile=true -p:DebugType=None -p:DebugSymbols=false -o $publishDir

New-Item -ItemType Directory -Path $payloadDir -Force | Out-Null
Copy-Item (Join-Path $publishDir "*") $payloadDir -Recurse -Force

Copy-Item (Join-Path $PSScriptRoot "Setup.ps1") (Join-Path $stagingDir "Setup.ps1") -Force
Copy-Item (Join-Path $PSScriptRoot "Uninstall.ps1") (Join-Path $stagingDir "Uninstall.ps1") -Force
Copy-Item (Join-Path $PSScriptRoot "Setup.cmd") (Join-Path $stagingDir "Setup.cmd") -Force

@"
Background Authenticator Installer Bundle
=======================================

Install:
1. Right-click Setup.cmd and choose Run as administrator (recommended),
   or run Setup.ps1 directly in PowerShell.
2. Follow on-screen prompts.

Uninstall:
- Run Uninstall.ps1 from this bundle, or the copy placed in the install folder.
"@ | Set-Content -Path (Join-Path $stagingDir "README.txt") -Encoding ASCII

Compress-Archive -Path (Join-Path $stagingDir "*") -DestinationPath $zipPath -Force

Write-Host "Installer created: $zipPath"
