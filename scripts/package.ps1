param(
    [string]$Version = "1.0.0"
)

$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $PSScriptRoot
$BuildScript = Join-Path $PSScriptRoot "build.ps1"
$DistDir = Join-Path $Root "dist"
$StageDir = Join-Path $DistDir "MySQLDarkTheme-v$Version"
$ZipPath = Join-Path $DistDir "MySQLDarkTheme-v$Version.zip"

& $BuildScript

if (Test-Path $StageDir) {
    Remove-Item -Path $StageDir -Recurse -Force
}
if (Test-Path $ZipPath) {
    Remove-Item -Path $ZipPath -Force
}

New-Item -ItemType Directory -Force -Path $StageDir | Out-Null
New-Item -ItemType Directory -Force -Path (Join-Path $StageDir "themes") | Out-Null

Copy-Item -Path (Join-Path $Root "build\MySQLDarkTheme.Engine.dll") -Destination $StageDir -Force
Copy-Item -Path (Join-Path $Root "src\plugin\mysqldarktheme_grt.py") -Destination $StageDir -Force
Copy-Item -Path (Join-Path $Root "themes\*.json") -Destination (Join-Path $StageDir "themes") -Force
Copy-Item -Path (Join-Path $Root "README.md") -Destination $StageDir -Force

# Standalone installer script inside the zip root
$InstallPs1 = @'
$ErrorActionPreference = "Stop"
$Here = $PSScriptRoot
$WbUserDir = Join-Path $env:APPDATA "MySQL\Workbench"
$ModulesDir = Join-Path $WbUserDir "modules"
$ThemeDataDir = Join-Path $WbUserDir "mysqldarktheme"
$ThemesDestDir = Join-Path $ThemeDataDir "themes"

New-Item -ItemType Directory -Force -Path $ModulesDir | Out-Null
New-Item -ItemType Directory -Force -Path $ThemeDataDir | Out-Null
New-Item -ItemType Directory -Force -Path $ThemesDestDir | Out-Null

$DestDll = Join-Path $ThemeDataDir "MySQLDarkTheme.Engine.dll"
if ((Get-Process -Name "MySQLWorkbench" -ErrorAction SilentlyContinue) -and (Test-Path $DestDll)) {
    try {
        $fs = [System.IO.File]::Open($DestDll, 'Open', 'ReadWrite', 'None')
        $fs.Close()
    } catch {
        Write-Host ""
        Write-Host "MySQL Workbench is currently running and has MySQLDarkTheme.Engine.dll locked." -ForegroundColor Red
        Write-Host "Please close MySQL Workbench first, then re-run install.ps1." -ForegroundColor Yellow
        exit 1
    }
}

Copy-Item -Path (Join-Path $Here "mysqldarktheme_grt.py") -Destination (Join-Path $ModulesDir "mysqldarktheme_grt.py") -Force
Copy-Item -Path (Join-Path $Here "MySQLDarkTheme.Engine.dll") -Destination $DestDll -Force
Copy-Item -Path (Join-Path $Here "themes\*.json") -Destination $ThemesDestDir -Force

Write-Host ""
Write-Host "MySQLDarkTheme installed successfully!" -ForegroundColor Green
Write-Host "Restart MySQL Workbench to activate the dark theme." -ForegroundColor Yellow
'@
Set-Content -Path (Join-Path $StageDir "install.ps1") -Value $InstallPs1 -Encoding UTF8

Copy-Item -Path (Join-Path $PSScriptRoot "uninstall.ps1") -Destination (Join-Path $StageDir "uninstall.ps1") -Force

$InstallBat = "@echo off`r`npowershell -NoProfile -ExecutionPolicy Bypass -File `"%~dp0install.ps1`"`r`npause`r`n"
Set-Content -Path (Join-Path $StageDir "Install.bat") -Value $InstallBat -Encoding ASCII

$UninstallBat = "@echo off`r`npowershell -NoProfile -ExecutionPolicy Bypass -File `"%~dp0uninstall.ps1`"`r`npause`r`n"
Set-Content -Path (Join-Path $StageDir "Uninstall.bat") -Value $UninstallBat -Encoding ASCII

Compress-Archive -Path "$StageDir\*" -DestinationPath $ZipPath -Force
Remove-Item -Path $StageDir -Recurse -Force

Write-Host "Created release package: $ZipPath" -ForegroundColor Green
