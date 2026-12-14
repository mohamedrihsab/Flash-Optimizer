use std::sync::Mutex;
use std::time::Duration;

use crate::winapi::*;

static PREV_CPU_TIMES: Mutex<Option<(u64, u64, u64)>> = Mutex::new(None);

#[derive(Debug, Clone)]
pub struct SystemMetrics {
    pub cpu_usage_percent: f64,
    pub memory_load_percent: u32,
    pub total_ram_mb: u64,
    pub used_ram_mb: u64,
    pub available_ram_mb: u64,
    pub commit_total_mb: u64,
    pub commit_limit_mb: u64,
    pub process_count: u32,
    pub thread_count: u32,
    pub handle_count: u32,
    pub uptime_seconds: u64,
    pub logical_cores: u32,
}

fn read_cpu_times() -> (u64, u64, u64) {
    let mut idle = FILETIME::default();
    let mut kernel = FILETIME::default();
    let mut user = FILETIME::default();
    unsafe {
        GetSystemTimes(&mut idle, &mut kernel, &mut user);
    }
    (idle.to_u64(), kernel.to_u64(), user.to_u64())
}

pub fn sample_metrics() -> SystemMetrics {
    let cpu_pct = {
        let mut guard = PREV_CPU_TIMES.lock().unwrap_or_else(|e| e.into_inner());
        let prev = match *guard {
            Some(v) => v,
            None => {
                let first = read_cpu_times();
                std::thread::sleep(Duration::from_millis(120));
                first
            }
        };
        let curr = read_cpu_times();
        *guard = Some(curr);

        let idle_diff = curr.0.saturating_sub(prev.0);
        let kernel_diff = curr.1.saturating_sub(prev.1);
        let user_diff = curr.2.saturating_sub(prev.2);
        let total = kernel_diff.saturating_add(user_diff);
        if total == 0 {
            0.0
        } else {
            let busy = total.saturating_sub(idle_diff);
            ((busy as f64 / total as f64) * 100.0).clamp(0.0, 100.0)
        }
    };

    let mut mem = MEMORYSTATUSEX {
        dwLength: std::mem::size_of::<MEMORYSTATUSEX>() as DWORD,
        dwMemoryLoad: 0,
        ullTotalPhys: 0,
        ullAvailPhys: 0,
        ullTotalPageFile: 0,
        ullAvailPageFile: 0,
        ullTotalVirtual: 0,
        ullAvailVirtual: 0,
        ullAvailExtendedVirtual: 0,
    };
    unsafe {
        GlobalMemoryStatusEx(&mut mem);
    }

    let mut perf = PERFORMANCE_INFORMATION {
        cb: std::mem::size_of::<PERFORMANCE_INFORMATION>() as DWORD,
        ..Default::default()
    };
    unsafe {
        GetPerformanceInfo(&mut perf, perf.cb);
    }

    let mut sys_info = SYSTEM_INFO::default();
    unsafe {
        GetSystemInfo(&mut sys_info);
    }

    let total_mb = mem.ullTotalPhys / (1024 * 1024);
    let avail_mb = mem.ullAvailPhys / (1024 * 1024);
    let used_mb = total_mb.saturating_sub(avail_mb);
    let page_size = perf.PageSize.max(4096) as u64;
    let commit_total_mb = (perf.CommitTotal as u64 * page_size) / (1024 * 1024);
    let commit_limit_mb = (perf.CommitLimit as u64 * page_size) / (1024 * 1024);
    let uptime_seconds = unsafe { GetTickCount64() } / 1000;

    SystemMetrics {
        cpu_usage_percent: (cpu_pct * 10.0).round() / 10.0,
        memory_load_percent: mem.dwMemoryLoad,
        total_ram_mb: total_mb,
        used_ram_mb: used_mb,
        available_ram_mb: avail_mb,
        commit_total_mb,
        commit_limit_mb,
        process_count: perf.ProcessCount,
        thread_count: perf.ThreadCount,
        handle_count: perf.HandleCount,
        uptime_seconds,
        logical_cores: sys_info.dwNumberOfProcessors,
    }
}

pub fn metrics_to_json(m: &SystemMetrics) -> String {
    format!(
        "{{\"cpuUsagePercent\":{:.1},\"memoryLoadPercent\":{},\"totalRamMb\":{},\"usedRamMb\":{},\"availableRamMb\":{},\"commitTotalMb\":{},\"commitLimitMb\":{},\"processCount\":{},\"threadCount\":{},\"handleCount\":{},\"uptimeSeconds\":{},\"logicalCores\":{}}}",
        m.cpu_usage_percent,
        m.memory_load_percent,
        m.total_ram_mb,
        m.used_ram_mb,
        m.available_ram_mb,
        m.commit_total_mb,
        m.commit_limit_mb,
        m.process_count,
        m.thread_count,
        m.handle_count,
        m.uptime_seconds,
        m.logical_cores
    )
}

pub fn trim_memory_and_standby(purge_standby: bool) -> String {
    let before = sample_metrics();
    let mut pids = vec![0u32; 4096];
    let mut needed: DWORD = 0;
    let ok = unsafe {
        EnumProcesses(
            pids.as_mut_ptr(),
            (pids.len() * std::mem::size_of::<DWORD>()) as DWORD,
            &mut needed,
        )
    };

    let mut trimmed_count: u32 = 0;
    if ok != 0 {
        let count = (needed as usize / std::mem::size_of::<DWORD>()).min(pids.len());
        for &pid in &pids[..count] {
            if pid <= 4 {
                continue;
            }
            unsafe {
                let h = OpenProcess(PROCESS_SET_QUOTA | PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
                if !h.is_null() {
                    if EmptyWorkingSet(h) != 0 {
                        trimmed_count += 1;
                    }
                    CloseHandle(h);
                }
            }
        }
    }

    let mut standby_purged = false;
    if purge_standby {
        let _ = crate::privilege::enable_privilege("SeProfileSingleProcessPrivilege");
        let mut cmd: DWORD = MEMORY_FLUSH_MODIFIED_LIST;
        unsafe {
            let _ = NtSetSystemInformation(
                SYSTEM_MEMORY_LIST_INFORMATION,
                &mut cmd as *mut DWORD as *mut std::ffi::c_void,
                std::mem::size_of::<DWORD>() as DWORD,
            );
            let mut purge_cmd: DWORD = MEMORY_PURGE_STANDBY_LIST;
            let status = NtSetSystemInformation(
                SYSTEM_MEMORY_LIST_INFORMATION,
                &mut purge_cmd as *mut DWORD as *mut std::ffi::c_void,
                std::mem::size_of::<DWORD>() as DWORD,
            );
            standby_purged = status == 0;
        }
    }

    let after = sample_metrics();
    let freed_mb = after.available_ram_mb.saturating_sub(before.available_ram_mb);

    format!(
        "{{\"trimmedProcesses\":{},\"standbyPurged\":{},\"beforeAvailableMb\":{},\"afterAvailableMb\":{},\"freedMb\":{}}}",
        trimmed_count, standby_purged, before.available_ram_mb, after.available_ram_mb, freed_mb
    )
}

pub fn get_timer_resolution_json() -> String {
    let mut min_res: DWORD = 0;
    let mut max_res: DWORD = 0;
    let mut cur_res: DWORD = 0;
    let status = unsafe { NtQueryTimerResolution(&mut min_res, &mut max_res, &mut cur_res) };
    let ok = status == 0;
    format!(
        "{{\"ok\":{},\"minMs\":{:.3},\"maxMs\":{:.3},\"currentMs\":{:.3}}}",
        ok,
        min_res as f64 / 10_000.0,
        max_res as f64 / 10_000.0,
        cur_res as f64 / 10_000.0
    )
}

pub fn set_timer_resolution_json(desired_100ns: u32, enable: bool) -> String {
    let mut min_res: DWORD = 0;
    let mut max_res: DWORD = 0;
    let mut cur_res: DWORD = 0;
    unsafe {
        let _ = NtQueryTimerResolution(&mut min_res, &mut max_res, &mut cur_res);
        let status = NtSetTimerResolution(desired_100ns, if enable { 1 } else { 0 }, &mut cur_res);
        let ok = status == 0;
        format!(
            "{{\"ok\":{},\"minMs\":{:.3},\"maxMs\":{:.3},\"currentMs\":{:.3}}}",
            ok,
            min_res as f64 / 10_000.0,
            max_res as f64 / 10_000.0,
            cur_res as f64 / 10_000.0
        )
    }
}

pub fn get_power_telemetry_json() -> String {
    let mut power = SYSTEM_POWER_STATUS::default();
    unsafe {
        GetSystemPowerStatus(&mut power);
    }
    let has_battery = power.BatteryFlag != 128 && power.BatteryFlag != 255;
    let on_ac = power.ACLineStatus == 1;
    let pct = if power.BatteryLifePercent <= 100 { power.BatteryLifePercent } else { 100 };
    let saver = (power.SystemStatusFlag & 1) != 0;
    let life_secs = if power.BatteryLifeTime == u32::MAX { -1i64 } else { power.BatteryLifeTime as i64 };
    format!(
        "{{\"hasBattery\":{},\"onAcPower\":{},\"batteryPercent\":{},\"batterySaverActive\":{},\"batteryLifeSeconds\":{}}}",
        has_battery, on_ac, pct, saver, life_secs
    )
}

pub fn boost_watched_processes_json(exe_names_csv: &str, high_priority: bool) -> String {
    let targets: Vec<String> = exe_names_csv
        .split(',')
        .map(|s| s.trim().to_ascii_lowercase())
        .filter(|s| !s.is_empty())
        .collect();
    if targets.is_empty() {
        return "{\"matchedCount\":0,\"boostedCount\":0,\"matchedExes\":[]}".to_string();
    }

    let prio = if high_priority { HIGH_PRIORITY_CLASS } else { ABOVE_NORMAL_PRIORITY_CLASS };
    let mut matched_exes: Vec<String> = Vec::new();
    let mut boosted_count: u32 = 0;

    unsafe {
        let snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if snap == INVALID_HANDLE_VALUE || snap.is_null() {
            return "{\"matchedCount\":0,\"boostedCount\":0,\"matchedExes\":[]}".to_string();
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
                    if targets.iter().any(|t| t == &exe_lower) {
                        if !matched_exes.iter().any(|m| m.eq_ignore_ascii_case(&exe_name)) {
                            matched_exes.push(exe_name.clone());
                        }
                        let h = OpenProcess(PROCESS_SET_INFORMATION | PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
                        if !h.is_null() {
                            if SetPriorityClass(h, prio) != 0 {
                                boosted_count += 1;
                            }
                            CloseHandle(h);
                        }
                    }
                }
                if Process32NextW(snap, &mut entry) == 0 {
                    break;
                }
            }
        }
        CloseHandle(snap);
    }

    let quoted: Vec<String> = matched_exes.iter().map(|s| crate::json::json_escape(s)).collect();
    format!(
        "{{\"matchedCount\":{},\"boostedCount\":{},\"matchedExes\":[{}]}}",
        matched_exes.len(),
        boosted_count,
        quoted.join(",")
    )
}

pub fn trim_self_working_set_mb() -> f64 {
    unsafe {
        let h = GetCurrentProcess();
        let _ = EmptyWorkingSet(h);
        let mut pmc = PROCESS_MEMORY_COUNTERS {
            cb: std::mem::size_of::<PROCESS_MEMORY_COUNTERS>() as DWORD,
            ..Default::default()
        };
        if GetProcessMemoryInfo(h, &mut pmc, pmc.cb) != 0 {
            return (pmc.WorkingSetSize as f64 / (1024.0 * 1024.0) * 10.0).round() / 10.0;
        }
    }
    0.0
}
