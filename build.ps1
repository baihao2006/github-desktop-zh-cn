#!/usr/bin/env pwsh
<#
.SYNOPSIS
    One-command build pipeline for github-desktop-zh-cn:
    1. Audit locale JSON files (optional live coverage check via -AppDir)
    2. Compile dist/zh-cn.pack.json & dist/zh-cn.pack.json.gz
    3. Run C# core unit tests (Patcher.Tests)
    4. Build standalone zero-dependency single-file dist/GitHubDesktop-zh-CN.exe
    5. Generate dist/SHA256SUMS.txt
#>
param(
    [string]$AppDir = "",
    [switch]$SkipTests,
    [string]$Version = "1.0.0"
)

$ErrorActionPreference = "Stop"
$Root = Split-Path -Parent $MyInvocation.MyCommand.Path
Push-Location $Root

try {
    # Ensure tools dependencies exist
    if (-not (Test-Path "tools\node_modules\acorn")) {
        Write-Host "[1/5] Installing Node.js dev dependencies (acorn)..." -ForegroundColor Cyan
        Push-Location tools
        npm ci --no-audit --no-fund
        Pop-Location
    }

    Write-Host "[1/5] Auditing zh-CN locale files..." -ForegroundColor Cyan
    if ($AppDir -and (Test-Path $AppDir)) {
        node tools/audit.mjs --app $AppDir
    } else {
        node tools/audit.mjs --schema-only
    }
    if ($LASTEXITCODE -ne 0) { throw "Locale audit failed." }

    Write-Host "[2/5] Compiling zh-cn.pack.json & zh-cn.pack.json.gz..." -ForegroundColor Cyan
    node tools/build-pack.mjs
    if ($LASTEXITCODE -ne 0) { throw "Pack build failed." }

    if (-not (Test-Path "src\Patcher.App\Assets\app.ico")) {
        node tools/gen-icon.mjs src/Patcher.App/Assets/app.ico
    }

    # Disable unrelated optional .NET SDK workload resolution when targeting net48
    $env:MSBuildEnableWorkloadResolver = "false"

    if (-not $SkipTests) {
        Write-Host "[3/5] Running C# Patcher.Tests..." -ForegroundColor Cyan
        dotnet run --project src/Patcher.Tests/Patcher.Tests.csproj -c Release
        if ($LASTEXITCODE -ne 0) { throw "Patcher.Tests failed." }
    } else {
        Write-Host "[3/5] Skipping C# tests (-SkipTests)." -ForegroundColor Yellow
    }

    Write-Host "[4/5] Building standalone single-file GitHubDesktop-zh-CN.exe (net48, v$Version)..." -ForegroundColor Cyan
    dotnet build src/Patcher.App/Patcher.App.csproj -c Release `
        "-p:Version=$Version" `
        "-p:AssemblyVersion=$Version.0" `
        "-p:FileVersion=$Version.0"
    if ($LASTEXITCODE -ne 0) { throw "WPF app build failed." }

    $builtExe = Join-Path $Root "src\Patcher.App\bin\Release\net48\GitHubDesktop-zh-CN.exe"
    if (-not (Test-Path $builtExe)) { throw "Expected output exe not found: $builtExe" }

    $distExe = Join-Path $Root "dist\GitHubDesktop-zh-CN.exe"
    Copy-Item $builtExe $distExe -Force

    Write-Host "[5/5] Generating dist/SHA256SUMS.txt..." -ForegroundColor Cyan
    $sumLines = @()
    foreach ($name in @("GitHubDesktop-zh-CN.exe", "zh-cn.pack.json", "zh-cn.pack.json.gz")) {
        $p = Join-Path $Root "dist\$name"
        if (Test-Path $p) {
            $h = (Get-FileHash $p -Algorithm SHA256).Hash.ToLowerInvariant()
            $sumLines += "$h  $name"
        }
    }
    [System.IO.File]::WriteAllText((Join-Path $Root "dist\SHA256SUMS.txt"), ($sumLines -join "`n") + "`n", (New-Object System.Text.UTF8Encoding($false)))

    $exeSizeKb = [Math]::Round((Get-Item $distExe).Length / 1024, 1)
    Write-Host "`nBuild succeeded!" -ForegroundColor Green
    Write-Host "  Executable : dist\GitHubDesktop-zh-CN.exe ($exeSizeKb KB, zero external dependencies)"
    Write-Host "  Dict Pack  : dist\zh-cn.pack.json"
    Write-Host "  Checksums  : dist\SHA256SUMS.txt"
}
finally {
    Pop-Location
}
