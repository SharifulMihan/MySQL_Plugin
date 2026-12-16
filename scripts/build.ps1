param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$Root = Split-Path -Parent $PSScriptRoot
$EngineDir = Join-Path $Root "src\engine"
$BuildDir = Join-Path $Root "build"
$OutDll = Join-Path $BuildDir "MySQLDarkTheme.Engine.dll"

$Csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $Csc)) {
    throw "Could not find .NET Framework 4.0 x64 compiler at $Csc"
}

if (-not (Test-Path $BuildDir)) {
    New-Item -ItemType Directory -Path $BuildDir | Out-Null
}

$CsFiles = Get-ChildItem -Path $EngineDir -Filter "*.cs" | ForEach-Object { $_.FullName }
if ($CsFiles.Count -eq 0) {
    throw "No C# source files found in $EngineDir"
}

$Args = @(
    "/nologo",
    "/target:library",
    "/platform:x64",
    "/optimize+",
    "/out:$OutDll",
    "/reference:System.dll",
    "/reference:System.Core.dll",
    "/reference:System.Drawing.dll",
    "/reference:System.Windows.Forms.dll",
    "/reference:System.Web.Extensions.dll"
) + $CsFiles

Write-Host "Building MySQLDarkTheme.Engine.dll..." -ForegroundColor Cyan
& $Csc @Args
if ($LASTEXITCODE -ne 0) {
    throw "csc.exe failed with exit code $LASTEXITCODE"
}

Write-Host "Build succeeded: $OutDll" -ForegroundColor Green
