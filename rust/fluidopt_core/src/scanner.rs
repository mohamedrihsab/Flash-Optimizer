use std::fs;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicU64, Ordering};

use crate::json::json_escape;
use crate::winapi::*;

struct CleanupTargetDef {
    id: &'static str,
    name: &'static str,
    description: &'static str,
    paths: Vec<PathBuf>,
    safe_by_default: bool,
}

fn expand_cleanup_targets() -> Vec<CleanupTargetDef> {
    let local_app = std::env::var("LOCALAPPDATA").unwrap_or_default();
    let user_temp = std::env::var("TEMP").unwrap_or_default();
    let win_dir = std::env::var("WINDIR").unwrap_or_else(|_| "C:\\Windows".to_string());
    let prog_data = std::env::var("ProgramData").unwrap_or_else(|_| "C:\\ProgramData".to_string());

    vec![
        CleanupTargetDef {
            id: "user_temp",
            name: "User Temp Files",
            description: "Temporary installer and application scratch files in %TEMP%",
            paths: vec![PathBuf::from(&user_temp)],
            safe_by_default: true,
        },
        CleanupTargetDef {
            id: "win_temp",
            name: "Windows Temp Files",
            description: "System-wide temporary files in C:\\Windows\\Temp",
            paths: vec![PathBuf::from(&win_dir).join("Temp")],
            safe_by_default: true,
        },
        CleanupTargetDef {
            id: "wu_cache",
            name: "Windows Update Download Cache",
            description: "Cached update installers already unpacked by Windows Update",
            paths: vec![PathBuf::from(&win_dir).join("SoftwareDistribution\\Download")],
            safe_by_default: true,
        },
        CleanupTargetDef {
            id: "delivery_opt",
            name: "Delivery Optimization Cache",
            description: "Peer-to-peer Windows Update cache files",
            paths: vec![PathBuf::from(&win_dir).join(
                "ServiceProfiles\\NetworkService\\AppData\\Local\\Microsoft\\Windows\\DeliveryOptimization\\Cache",
            )],
            safe_by_default: true,
        },
        CleanupTargetDef {
            id: "shader_cache",
            name: "DirectX & GPU Shader Caches",
            description: "Stale DirectX / NVIDIA / AMD shader cache files (rebuilt automatically when needed)",
            paths: vec![
                PathBuf::from(&local_app).join("D3DSCache"),
                PathBuf::from(&local_app).join("NVIDIA\\DXCache"),
                PathBuf::from(&local_app).join("AMD\\DxCache"),
            ],
            safe_by_default: true,
        },
        CleanupTargetDef {
            id: "crash_wer",
            name: "Crash Dumps & Error Reports",
            description: "Windows Error Reporting (WER) logs and crash minidumps",
            paths: vec![
                PathBuf::from(&win_dir).join("Minidump"),
                PathBuf::from(&local_app).join("CrashDumps"),
                PathBuf::from(&prog_data).join("Microsoft\\Windows\\WER\\ReportQueue"),
                PathBuf::from(&prog_data).join("Microsoft\\Windows\\WER\\ReportArchive"),
            ],
            safe_by_default: true,
        },
        CleanupTargetDef {
            id: "thumb_cache",
            name: "Explorer Thumbnail Cache",
            description: "Cached Explorer thumbnail databases (regenerates cleanly)",
            paths: vec![PathBuf::from(&local_app).join("Microsoft\\Windows\\Explorer")],
            safe_by_default: false,
        },
    ]
}

fn scan_dir_recursive(root: &Path, filter_thumb: bool, total_bytes: &AtomicU64, file_count: &AtomicU64) {
    let entries = match fs::read_dir(root) {
        Ok(e) => e,
        Err(_) => return,
    };
    for entry in entries.flatten() {
        let path = entry.path();
        let meta = match fs::symlink_metadata(&path) {
            Ok(m) => m,
            Err(_) => continue,
        };
        if meta.file_type().is_symlink() {
            continue;
        }
        if meta.is_dir() {
            scan_dir_recursive(&path, filter_thumb, total_bytes, file_count);
        } else if meta.is_file() {
            if filter_thumb {
                let name = entry.file_name().to_string_lossy().to_ascii_lowercase();
                if !name.starts_with("thumbcache_") {
                    continue;
                }
            }
            total_bytes.fetch_add(meta.len(), Ordering::Relaxed);
            file_count.fetch_add(1, Ordering::Relaxed);
        }
    }
}

fn clean_dir_recursive(root: &Path, filter_thumb: bool, remove_empty_dirs: bool, reclaimed: &AtomicU64, deleted: &AtomicU64, skipped: &AtomicU64) {
    let entries = match fs::read_dir(root) {
        Ok(e) => e,
        Err(_) => return,
    };
    for entry in entries.flatten() {
        let path = entry.path();
        let meta = match fs::symlink_metadata(&path) {
            Ok(m) => m,
            Err(_) => continue,
        };
        if meta.file_type().is_symlink() {
            continue;
        }
        if meta.is_dir() {
            clean_dir_recursive(&path, filter_thumb, true, reclaimed, deleted, skipped);
            if remove_empty_dirs && !filter_thumb {
                let _ = fs::remove_dir(&path);
            }
        } else if meta.is_file() {
            if filter_thumb {
                let name = entry.file_name().to_string_lossy().to_ascii_lowercase();
                if !name.starts_with("thumbcache_") {
                    continue;
                }
            }
            let size = meta.len();
            match fs::remove_file(&path) {
                Ok(_) => {
                    reclaimed.fetch_add(size, Ordering::Relaxed);
                    deleted.fetch_add(1, Ordering::Relaxed);
                }
                Err(_) => {
                    skipped.fetch_add(1, Ordering::Relaxed);
                }
            }
        }
    }
}

pub fn scan_cleanup_targets_json() -> String {
    let defs = expand_cleanup_targets();
    let results: Vec<String> = std::thread::scope(|s| {
        let handles: Vec<_> = defs
            .iter()
            .map(|def| {
                s.spawn(move || {
                    let total_bytes = AtomicU64::new(0);
                    let file_count = AtomicU64::new(0);
                    let is_thumb = def.id == "thumb_cache";
                    for p in &def.paths {
                        if p.exists() {
                            scan_dir_recursive(p, is_thumb, &total_bytes, &file_count);
                        }
                    }
                    format!(
                        "{{\"id\":{},\"name\":{},\"description\":{},\"bytes\":{},\"fileCount\":{},\"safeByDefault\":{}}}",
                        json_escape(def.id),
                        json_escape(def.name),
                        json_escape(def.description),
                        total_bytes.load(Ordering::Relaxed),
                        file_count.load(Ordering::Relaxed),
                        def.safe_by_default
                    )
                })
            })
            .collect();

        handles.into_iter().map(|h| h.join().unwrap_or_default()).collect()
    });
    format!("[{}]", results.join(","))
}

pub fn clean_targets_json(target_ids_csv: &str) -> String {
    let selected: Vec<&str> = target_ids_csv
        .split(',')
        .map(|s| s.trim())
        .filter(|s| !s.is_empty())
        .collect();

    let defs = expand_cleanup_targets();
    let total_reclaimed = AtomicU64::new(0);
    let total_deleted = AtomicU64::new(0);
    let total_skipped = AtomicU64::new(0);

    let per_target: Vec<String> = std::thread::scope(|s| {
        let handles: Vec<_> = defs
            .iter()
            .filter(|d| selected.is_empty() || selected.contains(&d.id))
            .map(|def| {
                let reclaimed_ref = &total_reclaimed;
                let deleted_ref = &total_deleted;
                let skipped_ref = &total_skipped;
                s.spawn(move || {
                    let r = AtomicU64::new(0);
                    let d = AtomicU64::new(0);
                    let sk = AtomicU64::new(0);
                    let is_thumb = def.id == "thumb_cache";
                    for p in &def.paths {
                        if p.exists() {
                            clean_dir_recursive(p, is_thumb, false, &r, &d, &sk);
                        }
                    }
                    let rv = r.load(Ordering::Relaxed);
                    let dv = d.load(Ordering::Relaxed);
                    let sv = sk.load(Ordering::Relaxed);
                    reclaimed_ref.fetch_add(rv, Ordering::Relaxed);
                    deleted_ref.fetch_add(dv, Ordering::Relaxed);
                    skipped_ref.fetch_add(sv, Ordering::Relaxed);
                    format!(
                        "{{\"id\":{},\"reclaimedBytes\":{},\"deletedFiles\":{},\"skippedInUse\":{}}}",
                        json_escape(def.id),
                        rv,
                        dv,
                        sv
                    )
                })
            })
            .collect();
        handles.into_iter().map(|h| h.join().unwrap_or_default()).collect()
    });

    format!(
        "{{\"totalReclaimedBytes\":{},\"totalDeletedFiles\":{},\"totalSkippedInUse\":{},\"targets\":[{}]}}",
        total_reclaimed.load(Ordering::Relaxed),
        total_deleted.load(Ordering::Relaxed),
        total_skipped.load(Ordering::Relaxed),
        per_target.join(",")
    )
}

struct BottleneckRule {
    exe_lower: &'static str,
    category: &'static str,
    verdict: &'static str,
    recommendation: &'static str,
    can_disable_safely: bool,
    remediation_action: &'static str,
}

const CRITICAL_PROTECTED_EXES: &[&str] = &[
    "system",
    "registry",
    "smss.exe",
    "csrss.exe",
    "wininit.exe",
    "services.exe",
    "lsass.exe",
    "winlogon.exe",
    "dwm.exe",
    "explorer.exe",
    "svchost.exe",
    "fontdrvhost.exe",
    "sihost.exe",
    "ctfmon.exe",
    "taskhostw.exe",
    "msmpeng.exe",
    "securityhealthservice.exe",
    "fluidopt.exe",
];

const BOTTLENECK_RULES: &[BottleneckRule] = &[
    BottleneckRule {
        exe_lower: "onedrive.exe",
        category: "Cloud Sync",
        verdict: "Safe to disable if not syncing files",
        recommendation: "Continuous file watcher and sync I/O drains battery and RAM.",
        can_disable_safely: true,
        remediation_action: "tweak:bloat_onedrive_disable",
    },
    BottleneckRule {
        exe_lower: "widgets.exe",
        category: "Windows Bloat",
        verdict: "Safe to disable",
        recommendation: "WebView2-powered Windows 11 News & Weather widget panel wakes CPU in background.",
        can_disable_safely: true,
        remediation_action: "tweak:bloat_widgets",
    },
    BottleneckRule {
        exe_lower: "widgetservice.exe",
        category: "Windows Bloat",
        verdict: "Safe to disable",
        recommendation: "Background host for Windows 11 Widgets consuming RAM & periodic battery wakes.",
        can_disable_safely: true,
        remediation_action: "tweak:bloat_widgets",
    },
    BottleneckRule {
        exe_lower: "copilot.exe",
        category: "AI Shell Bloat",
        verdict: "Safe to disable",
        recommendation: "Background Windows Copilot host.",
        can_disable_safely: true,
        remediation_action: "tweak:bloat_copilot",
    },
    BottleneckRule {
        exe_lower: "phoneexperiencehost.exe",
        category: "Windows Bloat",
        verdict: "Safe to disable if not using Phone Link",
        recommendation: "Keeps mobile sync host active in background memory and network.",
        can_disable_safely: true,
        remediation_action: "end_process",
    },
    BottleneckRule {
        exe_lower: "crossdeviceservice.exe",
        category: "Windows Bloat",
        verdict: "Safe to disable if not using Phone Link",
        recommendation: "Cross-device camera/notification relay service waking CPU on battery.",
        can_disable_safely: true,
        remediation_action: "end_process",
    },
    BottleneckRule {
        exe_lower: "gamebar.exe",
        category: "Gaming Overlay",
        verdict: "Safe to disable if not using Xbox Game Bar",
        recommendation: "Overlay & background DVR hook adds frame-time variance and GPU/battery overhead.",
        can_disable_safely: true,
        remediation_action: "tweak:gpu_disable_gamedvr",
    },
    BottleneckRule {
        exe_lower: "gamebarftserver.exe",
        category: "Gaming Overlay",
        verdict: "Safe to disable",
        recommendation: "Xbox Game Bar background helper.",
        can_disable_safely: true,
        remediation_action: "tweak:gpu_disable_gamedvr",
    },
    BottleneckRule {
        exe_lower: "microsoftedgeupdate.exe",
        category: "Updater",
        verdict: "Safe to stop",
        recommendation: "Periodic Edge updater waking CPU in the background.",
        can_disable_safely: true,
        remediation_action: "end_process",
    },
    BottleneckRule {
        exe_lower: "msedgewebview2.exe",
        category: "WebView Host",
        verdict: "Review parent app",
        recommendation: "Embedded web runtime used by Widgets, Teams, and Office add-ins.",
        can_disable_safely: false,
        remediation_action: "none",
    },
    BottleneckRule {
        exe_lower: "teams.exe",
        category: "Communication",
        verdict: "Safe to close if idle",
        recommendation: "Heavy WebView background chat client consuming significant RAM and battery.",
        can_disable_safely: true,
        remediation_action: "end_process",
    },
    BottleneckRule {
        exe_lower: "ms-teams.exe",
        category: "Communication",
        verdict: "Safe to close if idle",
        recommendation: "Preinstalled Microsoft Teams client running in background.",
        can_disable_safely: true,
        remediation_action: "end_process",
    },
    BottleneckRule {
        exe_lower: "searchindexer.exe",
        category: "Indexing",
        verdict: "Caution — Start search depends on indexing",
        recommendation: "Background disk/CPU indexer; setting WSearch to Manual reduces battery/SSD activity.",
        can_disable_safely: true,
        remediation_action: "service:WSearch",
    },
    BottleneckRule {
        exe_lower: "ccxprocess.exe",
        category: "Vendor Updater",
        verdict: "Safe to stop if not using Creative Cloud",
        recommendation: "Adobe background sync and library daemon.",
        can_disable_safely: true,
        remediation_action: "end_process",
    },
    BottleneckRule {
        exe_lower: "cortana.exe",
        category: "Windows Bloat",
        verdict: "Safe to stop",
        recommendation: "Legacy Cortana background assistant.",
        can_disable_safely: true,
        remediation_action: "end_process",
    },
    BottleneckRule {
        exe_lower: "diagtrack.exe",
        category: "Telemetry",
        verdict: "Safe to disable",
        recommendation: "Windows Connected User Experiences & Telemetry agent.",
        can_disable_safely: true,
        remediation_action: "service:DiagTrack",
    },
];

fn read_proc_cpu_ticks(pid: DWORD) -> Option<u64> {
    unsafe {
        let h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
        if h.is_null() {
            return None;
        }
        let mut c = FILETIME::default();
        let mut e = FILETIME::default();
        let mut k = FILETIME::default();
        let mut u = FILETIME::default();
        let ok = GetProcessTimes(h, &mut c, &mut e, &mut k, &mut u);
        CloseHandle(h);
        if ok != 0 {
            Some(k.to_u64().saturating_add(u.to_u64()))
        } else {
            None
        }
    }
}

pub fn scan_bottlenecks_json() -> String {
    use std::collections::HashMap;
    use std::time::{Duration, Instant};

    let mut sys_info = SYSTEM_INFO::default();
    unsafe { GetSystemInfo(&mut sys_info); }
    let cores = sys_info.dwNumberOfProcessors.max(1) as f64;

    // Pass 1: snapshot PIDs & initial CPU times
    let mut t0_map: HashMap<DWORD, u64> = HashMap::new();
    let t0_time = Instant::now();
    unsafe {
        let snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if snap == INVALID_HANDLE_VALUE || snap.is_null() {
            return "[]".to_string();
        }
        let mut entry = PROCESSENTRY32W {
            dwSize: std::mem::size_of::<PROCESSENTRY32W>() as DWORD,
            cntUsage: 0,
            th32ProcessID: 0,
            th32DefaultHeapID: 0,
            th32ModuleID: 0,
            cntThreads: 0,
            th32ParentProcessID: 0,
            pcPriClassBase: 0,
            dwFlags: 0,
            szExeFile: [0; MAX_PATH],
        };
        if Process32FirstW(snap, &mut entry) != 0 {
            loop {
                let pid = entry.th32ProcessID;
                if pid > 4 {
                    if let Some(ticks) = read_proc_cpu_ticks(pid) {
                        t0_map.insert(pid, ticks);
                    }
                }
                if Process32NextW(snap, &mut entry) == 0 {
                    break;
                }
            }
        }
        CloseHandle(snap);
    }

    std::thread::sleep(Duration::from_millis(320));
    let elapsed_100ns = (t0_time.elapsed().as_secs_f64() * 10_000_000.0).max(1.0);

    // Pass 2: sample CPU delta, memory, and classify performance/battery impact
    let mut items = Vec::new();
    unsafe {
        let snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if snap == INVALID_HANDLE_VALUE || snap.is_null() {
            return "[]".to_string();
        }
        let mut entry = PROCESSENTRY32W {
            dwSize: std::mem::size_of::<PROCESSENTRY32W>() as DWORD,
            cntUsage: 0,
            th32ProcessID: 0,
            th32DefaultHeapID: 0,
            th32ModuleID: 0,
            cntThreads: 0,
            th32ParentProcessID: 0,
            pcPriClassBase: 0,
            dwFlags: 0,
            szExeFile: [0; MAX_PATH],
        };

        if Process32FirstW(snap, &mut entry) != 0 {
            loop {
                let pid = entry.th32ProcessID;
                if pid > 4 {
                    let exe_name = from_wide_z(&entry.szExeFile);
                    let exe_lower = exe_name.to_ascii_lowercase();
                    let h = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION | PROCESS_VM_READ, 0, pid);
                    let mut working_set_mb = 0.0f64;
                    let mut path_str = String::new();
                    if !h.is_null() {
                        let mut pmc = PROCESS_MEMORY_COUNTERS {
                            cb: std::mem::size_of::<PROCESS_MEMORY_COUNTERS>() as DWORD,
                            ..Default::default()
                        };
                        if GetProcessMemoryInfo(h, &mut pmc, pmc.cb) != 0 {
                            working_set_mb = (pmc.WorkingSetSize as f64 / (1024.0 * 1024.0) * 10.0).round() / 10.0;
                        }
                        let mut path_buf = [0u16; 512];
                        let mut len = path_buf.len() as DWORD;
                        if QueryFullProcessImageNameW(h, 0, path_buf.as_mut_ptr(), &mut len) != 0 {
                            path_str = String::from_utf16_lossy(&path_buf[..len as usize]);
                        }
                        CloseHandle(h);
                    }

                    let cpu_percent = match (t0_map.get(&pid), read_proc_cpu_ticks(pid)) {
                        (Some(&t0), Some(t1)) => {
                            let pct = ((t1.saturating_sub(t0) as f64) / (elapsed_100ns * cores)) * 100.0;
                            ((pct * 10.0).round() / 10.0).clamp(0.0, 100.0)
                        }
                        _ => 0.0,
                    };

                    let is_critical = CRITICAL_PROTECTED_EXES.contains(&exe_lower.as_str());
                    let rule_opt = BOTTLENECK_RULES.iter().find(|r| r.exe_lower == exe_lower);

                    if rule_opt.is_some() || cpu_percent >= 2.0 || working_set_mb >= 180.0 {
                        let (category, verdict, recommendation, can_disable, action) = if let Some(rule) = rule_opt {
                            (
                                rule.category,
                                rule.verdict,
                                rule.recommendation,
                                rule.can_disable_safely && !is_critical,
                                if is_critical { "none" } else { rule.remediation_action },
                            )
                        } else if is_critical {
                            (
                                "System Process",
                                "System Critical (Protected)",
                                "Core Windows component — do not terminate or disable.",
                                false,
                                "none",
                            )
                        } else if cpu_percent >= 5.0 {
                            (
                                "High CPU / Battery Drain",
                                "Active CPU & battery consumer",
                                "Sustained CPU usage drains battery and raises fan noise; stop if unused.",
                                true,
                                "end_process",
                            )
                        } else if cpu_percent >= 2.0 && working_set_mb < 180.0 {
                            (
                                "Active Background CPU",
                                "Moderate CPU activity",
                                "Active background CPU polling; close if not currently in use.",
                                true,
                                "end_process",
                            )
                        } else {
                            (
                                "High Memory Consumer",
                                "Heavy RAM usage",
                                "Consuming notable memory; close or disable startup if unused.",
                                true,
                                "end_process",
                            )
                        };

                        let bloat_bonus = if rule_opt.is_some() { 20.0 } else { 0.0 };
                        let drain_score = ((cpu_percent * 6.0) + (working_set_mb / 20.0) + bloat_bonus)
                            .clamp(5.0, 100.0)
                            .round() as u32;
                        let impact_level = if drain_score >= 60 || cpu_percent >= 8.0 {
                            "High"
                        } else if drain_score >= 30 || cpu_percent >= 2.0 || working_set_mb >= 150.0 {
                            "Medium"
                        } else {
                            "Low"
                        };

                        items.push((
                            drain_score,
                            working_set_mb,
                            format!(
                                "{{\"pid\":{},\"name\":{},\"cpuPercent\":{:.1},\"workingSetMb\":{:.1},\"threads\":{},\"drainScore\":{},\"impactLevel\":{},\"category\":{},\"verdict\":{},\"recommendation\":{},\"canDisableSafely\":{},\"remediationAction\":{},\"path\":{}}}",
                                pid,
                                json_escape(&exe_name),
                                cpu_percent,
                                working_set_mb,
                                entry.cntThreads,
                                drain_score,
                                json_escape(impact_level),
                                json_escape(category),
                                json_escape(verdict),
                                json_escape(recommendation),
                                can_disable,
                                json_escape(action),
                                json_escape(&path_str)
                            ),
                        ));
                    }
                }
                if Process32NextW(snap, &mut entry) == 0 {
                    break;
                }
            }
        }
        CloseHandle(snap);
    }

    items.sort_by(|a, b| {
        b.0.cmp(&a.0)
            .then_with(|| b.1.partial_cmp(&a.1).unwrap_or(std::cmp::Ordering::Equal))
    });
    let json_items: Vec<String> = items.into_iter().take(45).map(|(_, _, s)| s).collect();
    format!("[{}]", json_items.join(","))
}
