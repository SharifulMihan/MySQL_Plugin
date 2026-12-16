param(
    [switch]$ForceBuild
)

$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $PSScriptRoot
$BuildScript = Join-Path $PSScriptRoot "build.ps1"
$BuiltDll = Join-Path $Root "build\MySQLDarkTheme.Engine.dll"
$ReleaseDll = Join-Path $PSScriptRoot "MySQLDarkTheme.Engine.dll"

# Locate source files (supports both repo layout and packaged release layout)
if (Test-Path (Join-Path $Root "src\plugin\mysqldarktheme_grt.py")) {
    $PluginPy = Join-Path $Root "src\plugin\mysqldarktheme_grt.py"
    $ThemesSrc = Join-Path $Root "themes"
    if ($ForceBuild -or -not (Test-Path $BuiltDll)) {
        & $BuildScript
    }
    $EngineDll = $BuiltDll
} elseif (Test-Path (Join-Path $PSScriptRoot "mysqldarktheme_grt.py")) {
    $PluginPy = Join-Path $PSScriptRoot "mysqldarktheme_grt.py"
    $ThemesSrc = Join-Path $PSScriptRoot "themes"
    $EngineDll = $ReleaseDll
} else {
    throw "Cannot locate MySQLDarkTheme plugin files."
}

if (-not (Test-Path $EngineDll)) {
    throw "Missing MySQLDarkTheme.Engine.dll at $EngineDll"
}

$WbUserDir = Join-Path $env:APPDATA "MySQL\Workbench"
$ModulesDir = Join-Path $WbUserDir "modules"
$ThemeDataDir = Join-Path $WbUserDir "mysqldarktheme"
$ThemesDestDir = Join-Path $ThemeDataDir "themes"

New-Item -ItemType Directory -Force -Path $ModulesDir | Out-Null
New-Item -ItemType Directory -Force -Path $ThemeDataDir | Out-Null
New-Item -ItemType Directory -Force -Path $ThemesDestDir | Out-Null

$DestDll = Join-Path $ThemeDataDir "MySQLDarkTheme.Engine.dll"
$RunningWb = Get-Process -Name "MySQLWorkbench" -ErrorAction SilentlyContinue
if ($RunningWb -and (Test-Path $DestDll)) {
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

Copy-Item -Path $PluginPy -Destination (Join-Path $ModulesDir "mysqldarktheme_grt.py") -Force
Copy-Item -Path $EngineDll -Destination $DestDll -Force

if (Test-Path $ThemesSrc) {
    Get-ChildItem -Path $ThemesSrc -Filter "*.json" | ForEach-Object {
        Copy-Item -Path $_.FullName -Destination (Join-Path $ThemesDestDir $_.Name) -Force
    }
}

Write-Host ""
Write-Host "MySQLDarkTheme installed successfully!" -ForegroundColor Green
Write-Host "  Plugin : $ModulesDir\mysqldarktheme_grt.py"
Write-Host "  Engine : $ThemeDataDir\MySQLDarkTheme.Engine.dll"
Write-Host "  Themes : $ThemesDestDir"
Write-Host ""
Write-Host "Restart MySQL Workbench to activate the dark theme." -ForegroundColor Yellow
