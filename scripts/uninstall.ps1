$ErrorActionPreference = "Stop"

$WbUserDir = Join-Path $env:APPDATA "MySQL\Workbench"
$PluginPy = Join-Path $WbUserDir "modules\mysqldarktheme_grt.py"
$PluginPyc = Join-Path $WbUserDir "modules\__pycache__\mysqldarktheme_grt*.pyc"
$ThemeDataDir = Join-Path $WbUserDir "mysqldarktheme"

$RemovedAny = $false

if (Test-Path $PluginPy) {
    Remove-Item -Path $PluginPy -Force
    Write-Host "Removed $PluginPy" -ForegroundColor Cyan
    $RemovedAny = $true
}

if (Test-Path $PluginPyc) {
    Remove-Item -Path $PluginPyc -Force
    $RemovedAny = $true
}

if (Test-Path $ThemeDataDir) {
    Remove-Item -Path $ThemeDataDir -Recurse -Force
    Write-Host "Removed $ThemeDataDir" -ForegroundColor Cyan
    $RemovedAny = $true
}

if ($RemovedAny) {
    Write-Host ""
    Write-Host "MySQLDarkTheme uninstalled cleanly." -ForegroundColor Green
    Write-Host "Restart MySQL Workbench to restore the default appearance." -ForegroundColor Yellow
} else {
    Write-Host "MySQLDarkTheme was not installed in $WbUserDir." -ForegroundColor Yellow
}
