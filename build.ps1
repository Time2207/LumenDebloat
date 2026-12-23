# Builds Lumen Debloat with the .NET Framework C# compiler that ships with Windows.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File build.ps1 [-Test] [-Run]
param(
    [switch]$Test,
    [switch]$Run
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = Join-Path $env:WINDIR "Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR "Microsoft.NET\Framework\v4.0.30319\csc.exe" }
if (-not (Test-Path $csc)) { throw "Could not find the .NET Framework C# compiler (csc.exe)." }

$dist = Join-Path $root "dist"
$build = Join-Path $root "build"
New-Item -ItemType Directory -Force -Path $dist | Out-Null
New-Item -ItemType Directory -Force -Path $build | Out-Null

$icon = Join-Path $root "assets\lumen.ico"
if (-not (Test-Path $icon)) {
    & (Join-Path $root "tools\make-icon.ps1") -Out $icon
}

$src = Get-ChildItem (Join-Path $root "src") -Filter *.cs | Sort-Object Name | ForEach-Object { $_.FullName }
$exe = Join-Path $dist "LumenDebloat.exe"
$manifest = Join-Path $root "src\app.manifest"

$uiArgs = @(
    "/nologo", "/target:winexe", "/platform:anycpu", "/optimize+", "/codepage:65001", "/warn:4",
    "/out:$exe",
    "/win32manifest:$manifest",
    "/win32icon:$icon",
    "/r:System.dll", "/r:System.Core.dll", "/r:System.Drawing.dll", "/r:System.Windows.Forms.dll",
    "/r:System.Xml.dll", "/r:System.Xml.Linq.dll"
) + $src

Write-Host "Compiling Lumen Debloat..."
& $csc @uiArgs
if ($LASTEXITCODE -ne 0) { throw "UI build failed." }
Write-Host ("Built " + $exe)

$testsExe = Join-Path $build "LumenDebloat.Tests.exe"
$testArgs = @(
    "/nologo", "/target:exe", "/platform:anycpu", "/optimize+", "/codepage:65001",
    "/out:$testsExe",
    "/r:System.dll", "/r:System.Core.dll", "/r:System.Xml.dll", "/r:System.Xml.Linq.dll"
) + @((Join-Path $root "src\Engine.cs"), (Join-Path $root "src\Catalog.cs"), (Join-Path $root "tests\EngineTests.cs"))

Write-Host "Compiling tests..."
& $csc @testArgs
if ($LASTEXITCODE -ne 0) { throw "Test build failed." }
Write-Host ("Built " + $testsExe)

if ($Test) {
    Write-Host "Running engine tests..."
    & $testsExe
    if ($LASTEXITCODE -ne 0) { throw "Tests failed with exit code $LASTEXITCODE." }
}

if ($Run) {
    Start-Process $exe -ArgumentList "--no-elevate"
}
