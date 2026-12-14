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

---

## References & Credits

### Open-Source Windows Optimization References
Flash Optimizer's tweak catalog includes research and policy/benchmark references from the following open-source Windows projects (see `src/FluidOpt.Core/TweakCatalog.cs`):

- **[AtlasOS (`Atlas-OS/Atlas`)](https://github.com/Atlas-OS/Atlas)** — VBS / HVCI (`EnableVirtualizationBasedSecurity`) gaming & syscall overhead benchmark reference
- **[ReviOS (`meetrevision/playbook`)](https://github.com/meetrevision/playbook)** — VBS / HVCI gaming & syscall overhead benchmark reference
- **[Win11Debloat (`Raphire/Win11Debloat`)](https://github.com/Raphire/Win11Debloat)** — Windows Recall (`DISM` / `DisableAIDataAnalysis`) removal and `CloudContent` / `ContentDeliveryManager` sponsored app suppression references
- **[Sophia Script for Windows (`farag2/Sophia-Script-for-Windows`)](https://github.com/farag2/Sophia-Script-for-Windows)** — Windows Defender MAPS / sample-submission privacy policy reference

### Core Stack & Platform APIs
- **[.NET 9](https://dotnet.microsoft.com/) (WPF)** — Flat dark/light desktop UI, CLI runner, and managed optimization engine (zero external NuGet dependencies)
- **[Rust](https://www.rust-lang.org/)** — Zero-dependency native Win32/NTAPI core (`fluidopt_core.dll`), CLI (`flashopt-cli.exe`), and GUI installer (`FlashOptimizerSetup.exe`)
- **Windows Native APIs:**
  - `cabinet.dll` (`COMPRESS_ALGORITHM_XPRESS_HUFF`) — XPRESS Huffman compression for Rollback Vault snapshots and installer payload packing
  - `bcrypt.dll` (`BCRYPT_SHA256_ALGORITHM`) — CNG SHA-256 verification for Rollback Vault integrity
  - `ntdll.dll` (`NtQueryTimerResolution`, `NtSetTimerResolution`, `NtSetSystemInformation`) — Timer resolution and standby memory list management
  - `dwmapi.dll` (`DwmSetWindowAttribute`) — Windows 11 dark mode and rounded window corner styling
  - `advapi32.dll` (`TrustedInstaller` service & token elevation) — Expert Mode system-level operations
  - `dism.exe` & `IOCTL_STORAGE_QUERY_PROPERTY` — Windows feature/reserved storage management and SSD seek-penalty detection

### Built-In DNS Benchmark & Switcher Providers
- **Cloudflare DNS** (`1.1.1.1` / `1.0.0.1`)
- **Google Public DNS** (`8.8.8.8` / `8.8.4.4`)
- **Quad9 Security** (`9.9.9.9` / `149.112.112.112`)
- **AdGuard DNS** (`94.140.14.14` / `94.140.15.15`)
