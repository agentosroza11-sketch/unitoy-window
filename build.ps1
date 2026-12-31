<#
.SYNOPSIS
    Build, test, publish, and package Unitoy (WinUI 3, .NET 10) for Windows x64 and ARM64.

.EXAMPLE
    .\build.ps1                         # Test + publish x64 & ARM64 + installers + zips
    .\build.ps1 -Arch x64 -SkipInstaller
    .\build.ps1 -Version 1.2.0 -SkipTests
#>
[CmdletBinding()]
param(
    [ValidateSet("x64", "arm64", "all")]
    [string]$Arch = "all",
    [string]$Configuration = "Release",
    [string]$Version = "1.6.0",
    [switch]$SkipTests,
    [switch]$SkipInstaller,
    [switch]$SkipZip,
    [switch]$Clean
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$appProj = Join-Path $root "src\Unitoy.App\Unitoy.App.csproj"
$testProj = Join-Path $root "tests\Unitoy.Tests\Unitoy.Tests.csproj"
$issFile = Join-Path $root "installer\Unitoy.iss"
$publishRoot = Join-Path $root "publish"
$distRoot = Join-Path $root "dist"

function Step([string]$msg) { Write-Host "`n==> $msg" -ForegroundColor Cyan }

function Invoke-Checked([scriptblock]$cmd, [string]$what) {
    & $cmd
    if ($LASTEXITCODE -ne 0) { throw "$what failed (exit code $LASTEXITCODE)" }
}

function Find-Iscc {
    $cmd = Get-Command iscc -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $candidates = @(
        "$env:ProgramFiles\Inno Setup 7\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 7\ISCC.exe",
        "$env:ProgramFiles\Inno Setup 6\ISCC.exe",
        "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe",
        "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe"
    )
    return $candidates | Where-Object { Test-Path $_ } | Select-Object -First 1
}

$targets = switch ($Arch) {
    "x64"   { @(@{ Rid = "win-x64";   Platform = "x64";   Tag = "x64" }) }
    "arm64" { @(@{ Rid = "win-arm64"; Platform = "ARM64"; Tag = "arm64" }) }
    default {
        @(
            @{ Rid = "win-x64";   Platform = "x64";   Tag = "x64" },
            @{ Rid = "win-arm64"; Platform = "ARM64"; Tag = "arm64" }
        )
    }
}

if ($Clean) {
    Step "Cleaning publish/ and dist/"
    Remove-Item $publishRoot, $distRoot -Recurse -Force -ErrorAction SilentlyContinue
}
New-Item -ItemType Directory -Force -Path $publishRoot, $distRoot | Out-Null

if (-not $SkipTests) {
    Step "Running unit tests"
    Invoke-Checked { dotnet test $testProj -c $Configuration } "dotnet test"
}

foreach ($t in $targets) {
    $out = Join-Path $publishRoot $t.Rid

    Step "Restoring ($($t.Rid))"
    Invoke-Checked { dotnet restore $appProj -r $t.Rid -p:Platform=$($t.Platform) } "dotnet restore ($($t.Rid))"

    Step "Publishing $($t.Rid) (self-contained, $Configuration)"
    Invoke-Checked {
        dotnet publish $appProj -c $Configuration -r $t.Rid -p:Platform=$($t.Platform) `
            -p:Version=$Version --self-contained true --no-restore -o $out
    } "dotnet publish ($($t.Rid))"

    if (-not $SkipZip) {
        Step "Creating portable archive ($($t.Tag))"
        $zip = Join-Path $distRoot "Unitoy-$Version-win-$($t.Tag).zip"
        Compress-Archive -Path (Join-Path $out "*") -DestinationPath $zip -Force
    }
}

if (-not $SkipInstaller) {
    $iscc = Find-Iscc
    if (-not $iscc) {
        Write-Warning "Inno Setup (ISCC.exe) not found. Install it with: scoop install inno-setup  (or winget install JRSoftware.InnoSetup). Skipping installers."
    }
    else {
        foreach ($t in $targets) {
            Step "Building installer ($($t.Tag))"
            Invoke-Checked { & $iscc "/DArch=$($t.Tag)" "/DAppVersion=$Version" $issFile } "Inno Setup ($($t.Tag))"
        }
    }
}

Step "Done. Artifacts in: $distRoot"
Get-ChildItem $distRoot -File | Select-Object Name, @{ N = "SizeMB"; E = { [math]::Round($_.Length / 1MB, 2) } } | Format-Table -AutoSize
