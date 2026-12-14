# Flash Optimizer v1.0.0

Initial release of **Flash Optimizer** — a lightweight Windows 11 (x64) optimization, debloating, and live system telemetry suite built with **.NET 9 (WPF)** and a **Native Rust Win32 Engine**.

## What's Included

- **65 Curated Windows 11 Optimizations** across Safe, Moderate, Aggressive, and Expert tiers:
  - Privacy & telemetry suppression, sponsored app blocking, Activity History & Recall payload removal
  - Gaming & latency tuning (HAGS, Windowed Game Optimizations, Raw Mouse, `Win32PrioritySeparation`, Nagle `TCPNoDelay`, USB Selective Suspend)
  - Storage & memory tuning (NTFS Last Access / 8.3 names, Reserved Storage reclaim, Memory Compression control, Kernel Paging control, Crash Dumps)
  - Expert Mode tools with TrustedInstaller elevation (Edge removal keeping WebView2 intact, Store removal, OneDrive uninstall, VBS/HVCI toggle, CPU Mitigations, Build Version Lock, Defender Privacy / Policy controls)
- **Staging Queue & Instant Apply Mode:** Review queued Apply/Revert actions in a unified batch bar, or enable *Instant Apply* for one-click safe changes.
- **Process & Battery Drain Analyzer + Advisors:** Native Win32 process CPU/RAM scanner, Windows Service optimizer, AppX bloat uninstaller, and Startup Manager.
- **Safety & Recovery:** XPRESS-compressed, SHA-256 verified Rollback Vault snapshots, Windows Update Drift Guard, and hardware guardrails (battery, SSD vs HDD, printer, Xbox).
- **Interactive Native Rust Installer (`FlashOptimizerSetup.exe`):** Compact Win32 GUI installer with folder selection, shortcut/task toggles, extraction progress bar, and clean uninstaller.
- **CLI Automation (`flashopt-cli.exe`):** Dry-run plans, preset application, drift checks, disk cleanup, and RAM trimming for scripts or Task Scheduler.

## Release Assets

- `FlashOptimizerSetup.exe` — Standalone Windows 11 (x64) GUI installer
- `flashopt-cli.exe` — Standalone Windows 11 (x64) CLI binary
- `SHA256SUMS.txt` — SHA-256 verification checksums for the release binaries

## System Requirements

- Windows 11 (x64)
- Administrator privileges for system-level tweaks and installation
