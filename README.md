# Flash Optimizer

> **Zero Bloat. Pure Speed.**  
> Lightweight Windows 11 optimization, debloating, and live system telemetry suite built with **.NET 9 (WPF)** and a **Native Rust Win32 Engine**.

---

## Author

- **Developer:** Mohamed Rihsab
- **Repository:** [github.com/mohamedrihsab/Flash-Optimizer](https://github.com/mohamedrihsab/Flash-Optimizer)

---

## Highlights

- **65 Curated Windows 11 Optimizations** across Safe, Moderate, Aggressive, and Expert tiers:
  - Privacy & Telemetry suppression, Sponsored App blocking, Activity History & Recall payload removal
  - Gaming & Latency tuning (HAGS, Windowed Game Optimizations, Raw Mouse, `Win32PrioritySeparation`, Nagle `TCPNoDelay`, USB Selective Suspend)
  - Storage & Memory tuning (NTFS Last Access / 8.3 names, Reserved Storage reclaim, Memory Compression control, Kernel Paging control, Crash Dumps)
  - Expert Mode tools with TrustedInstaller elevation (Edge removal keeping WebView2 intact, Store removal, OneDrive uninstall, VBS/HVCI toggle, CPU Mitigations, Build Version Lock, Defender Privacy / Policy controls)
- **Non-Intrusive Staging Queue + Instant Apply Mode:** Flip switches freely and review queued Apply/Revert actions in a unified batch bar—or turn on *Instant Apply* for one-click safe changes.
- **Process & Battery Drain Analyzer + Service/App Advisors:** Native Win32 process CPU/RAM scanner, Windows Service optimizer, AppX bloat uninstaller, and Startup Manager.
- **Safety First:** Every applied batch creates an **XPRESS-compressed, SHA-256 verified Rollback Vault** snapshot, plus **Windows Update Drift Guard** and hardware guardrails (battery, SSD vs HDD, printer, Xbox).
- **Interactive Native Rust Installer (`FlashOptimizerSetup.exe`):** Compact Win32 GUI wizard with folder browser, shortcut/task toggles, extraction progress bar, and clean uninstaller.
- **Full CLI Automation (`flashopt-cli.exe`):** Dry-run plans, preset application, drift checks, disk cleanup, and RAM trimming from scripts or Task Scheduler.

---

## Project Structure

```text
src/
  FluidOpt.Core/         # C# tweak catalog, engine, advisors, hardware guardrails
  FluidOpt.App/          # WPF flat dark/light UI, system tray service, CLI runner
rust/
  fluidopt_core/         # Native Win32 DLL (metrics, scanner, TrustedInstaller, SHA-256 vault) & CLI
  fluidopt_setup/        # XPRESS compressor packer & interactive Win32 GUI installer
tests/
  FluidOpt.Tests/        # Core engine, Rust FFI, and WPF smoke tests
scripts/
  build.ps1              # End-to-end Rust + .NET Release build, tests, and installer packaging
assets/                  # App icons & artwork
```

---

## Building From Source

### Prerequisites
- Windows 11 (x64)
- [.NET 9 SDK](https://dotnet.microsoft.com/)
- [Rust toolchain](https://rustup.rs/) (`stable-x86_64-pc-windows-msvc`)

### Build, Test & Package

```powershell
pwsh -NoProfile -ExecutionPolicy Bypass -File ".\scripts\build.ps1"
```

Artifacts are staged under `dist/`:
- `dist\FlashOptimizerSetup.exe` — Interactive standalone installer
- `dist\flashopt-cli.exe` — Standalone CLI binary
