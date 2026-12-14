$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$env:PATH = "$env:USERPROFILE\.cargo\bin;$env:PATH"

function Assert-ExitCode([string]$StepName) {
    if ($LASTEXITCODE -ne 0) {
        throw "$StepName failed with exit code $LASTEXITCODE"
    }
}

Write-Host "[1/5] Building Rust core engine (fluidopt_core.dll + flashopt-cli.exe)..." -ForegroundColor Cyan
Push-Location "$root\rust\fluidopt_core"
cargo test --offline -j 2
Assert-ExitCode "cargo test"
cargo build --release --offline
Assert-ExitCode "cargo build fluidopt_core"
Pop-Location

Write-Host "[2/5] Building C# WPF + Core (Release)..." -ForegroundColor Cyan
dotnet build "$root\src\FluidOpt.App\FluidOpt.App.csproj" -c Release
Assert-ExitCode "dotnet build FlashOptimizer"

Write-Host "[3/5] Running C# + Rust FFI unit tests..." -ForegroundColor Cyan
dotnet run --project "$root\tests\FluidOpt.Tests\FluidOpt.Tests.csproj" -c Release
Assert-ExitCode "dotnet test FluidOpt.Tests"

Write-Host "[4/5] Packing installer payload & building FlashOptimizerSetup.exe..." -ForegroundColor Cyan
Push-Location "$root\rust\fluidopt_setup"
cargo build --release --bin fluidopt-pack --offline
Assert-ExitCode "cargo build fluidopt-pack"

$appBin = "$root\src\FluidOpt.App\bin\Release\net9.0-windows\win-x64"
$cliExe = "$root\rust\fluidopt_core\target\release\flashopt-cli.exe"
$payload = "$root\rust\fluidopt_setup\payload.bin"

& "$root\rust\fluidopt_setup\target\release\fluidopt-pack.exe" $payload `
    "$appBin\FlashOptimizer.exe" `
    "$appBin\FlashOptimizer.dll" `
    "$appBin\FluidOpt.Core.dll" `
    "$appBin\FlashOptimizer.deps.json" `
    "$appBin\FlashOptimizer.runtimeconfig.json" `
    "$appBin\fluidopt_core.dll" `
    $cliExe
Assert-ExitCode "fluidopt-pack"

cargo build --release --bin FlashOptimizerSetup --offline
Assert-ExitCode "cargo build FlashOptimizerSetup"
Pop-Location

Write-Host "[5/5] Staging dist artifacts..." -ForegroundColor Cyan
New-Item -ItemType Directory -Force "$root\dist" | Out-Null
$destSetup = "$root\dist\FlashOptimizerSetup.exe"
try {
    Copy-Item "$root\rust\fluidopt_setup\target\release\FlashOptimizerSetup.exe" $destSetup -Force -ErrorAction Stop
    Remove-Item "$root\dist\FlashOptimizerSetup_latest.exe" -Force -ErrorAction SilentlyContinue
} catch {
    $destSetup = "$root\dist\FlashOptimizerSetup_latest.exe"
    Copy-Item "$root\rust\fluidopt_setup\target\release\FlashOptimizerSetup.exe" $destSetup -Force
    Write-Warning "FlashOptimizerSetup.exe is currently open; staged new build at $destSetup"
}
Copy-Item $cliExe "$root\dist\flashopt-cli.exe" -Force

Write-Host "Build complete! Installer: $destSetup" -ForegroundColor Green
Get-ChildItem "$root\dist" | Format-Table Name, Length, LastWriteTime
