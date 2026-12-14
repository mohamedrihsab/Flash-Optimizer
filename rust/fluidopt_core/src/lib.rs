pub mod hardware;
pub mod json;
pub mod metrics;
pub mod privilege;
pub mod scanner;
pub mod vault;
pub mod winapi;

use std::ffi::{CStr, CString};
use std::os::raw::{c_char, c_int};
use std::path::PathBuf;

use crate::json::json_escape;

fn into_c_str(s: String) -> *mut c_char {
    match CString::new(s) {
        Ok(c) => c.into_raw(),
        Err(_) => CString::new("{\"error\":\"interior nul byte\"}").unwrap().into_raw(),
    }
}

unsafe fn from_c_str<'a>(ptr: *const c_char) -> Option<&'a str> {
    if ptr.is_null() {
        return None;
    }
    CStr::from_ptr(ptr).to_str().ok()
}

#[no_mangle]
pub extern "C" fn fluidopt_core_version() -> *mut c_char {
    into_c_str("1.0.0-rust-native".to_string())
}

#[no_mangle]
pub unsafe extern "C" fn fluidopt_free_string(ptr: *mut c_char) {
    if !ptr.is_null() {
        drop(CString::from_raw(ptr));
    }
}

#[repr(C)]
pub struct NativeMetricsSnapshot {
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

#[no_mangle]
pub unsafe extern "C" fn fluidopt_get_metrics_fast(out: *mut NativeMetricsSnapshot) -> i32 {
    if out.is_null() {
        return 0;
    }
    let m = metrics::sample_metrics();
    *out = NativeMetricsSnapshot {
        cpu_usage_percent: m.cpu_usage_percent,
        memory_load_percent: m.memory_load_percent,
        total_ram_mb: m.total_ram_mb,
        used_ram_mb: m.used_ram_mb,
        available_ram_mb: m.available_ram_mb,
        commit_total_mb: m.commit_total_mb,
        commit_limit_mb: m.commit_limit_mb,
        process_count: m.process_count,
        thread_count: m.thread_count,
        handle_count: m.handle_count,
        uptime_seconds: m.uptime_seconds,
        logical_cores: m.logical_cores,
    };
    1
}

#[no_mangle]
pub extern "C" fn fluidopt_get_metrics_json() -> *mut c_char {
    let m = metrics::sample_metrics();
    into_c_str(metrics::metrics_to_json(&m))
}

#[no_mangle]
pub extern "C" fn fluidopt_get_hardware_json() -> *mut c_char {
    into_c_str(hardware::probe_hardware_json())
}

#[no_mangle]
pub extern "C" fn fluidopt_scan_cleanup_json() -> *mut c_char {
    into_c_str(scanner::scan_cleanup_targets_json())
}

#[no_mangle]
pub unsafe extern "C" fn fluidopt_clean_targets_json(target_ids_csv: *const c_char) -> *mut c_char {
    let csv = from_c_str(target_ids_csv).unwrap_or("");
    into_c_str(scanner::clean_targets_json(csv))
}

#[no_mangle]
pub extern "C" fn fluidopt_scan_bottlenecks_json() -> *mut c_char {
    into_c_str(scanner::scan_bottlenecks_json())
}

#[no_mangle]
pub extern "C" fn fluidopt_trim_memory_json(purge_standby: c_int) -> *mut c_char {
    into_c_str(metrics::trim_memory_and_standby(purge_standby != 0))
}

#[no_mangle]
pub extern "C" fn fluidopt_enable_privileges_json() -> *mut c_char {
    into_c_str(privilege::enable_all_maintenance_privileges())
}

#[no_mangle]
pub unsafe extern "C" fn fluidopt_run_trusted_installer_json(
    command_line: *const c_char,
    timeout_ms: u32,
) -> *mut c_char {
    let Some(cmd) = from_c_str(command_line) else {
        return into_c_str("{\"ok\":false,\"error\":\"null command_line\"}".to_string());
    };
    match privilege::run_as_trusted_installer(cmd, timeout_ms) {
        Ok(code) => into_c_str(format!("{{\"ok\":true,\"exitCode\":{}}}", code)),
        Err(e) => into_c_str(format!("{{\"ok\":false,\"error\":{}}}", json_escape(&e))),
    }
}

#[no_mangle]
pub unsafe extern "C" fn fluidopt_vault_save_json(
    vault_dir: *const c_char,
    snapshot_id: *const c_char,
    payload_utf8: *const c_char,
) -> *mut c_char {
    let dir = from_c_str(vault_dir)
        .filter(|s| !s.is_empty())
        .map(PathBuf::from)
        .unwrap_or_else(vault::default_vault_dir);
    let Some(id) = from_c_str(snapshot_id) else {
        return into_c_str("{\"ok\":false,\"error\":\"null snapshot_id\"}".to_string());
    };
    let Some(payload) = from_c_str(payload_utf8) else {
        return into_c_str("{\"ok\":false,\"error\":\"null payload\"}".to_string());
    };
    match vault::save_snapshot(&dir, id, payload.as_bytes()) {
        Ok(res) => into_c_str(res),
        Err(e) => into_c_str(format!("{{\"ok\":false,\"error\":{}}}", json_escape(&e))),
    }
}

#[no_mangle]
pub unsafe extern "C" fn fluidopt_vault_load_json(
    vault_dir: *const c_char,
    snapshot_id: *const c_char,
) -> *mut c_char {
    let dir = from_c_str(vault_dir)
        .filter(|s| !s.is_empty())
        .map(PathBuf::from)
        .unwrap_or_else(vault::default_vault_dir);
    let Some(id) = from_c_str(snapshot_id) else {
        return into_c_str("{\"ok\":false,\"error\":\"null snapshot_id\"}".to_string());
    };
    match vault::load_snapshot(&dir, id) {
        Ok(payload) => into_c_str(format!("{{\"ok\":true,\"payload\":{}}}", payload)),
        Err(e) => into_c_str(format!("{{\"ok\":false,\"error\":{}}}", json_escape(&e))),
    }
}

#[no_mangle]
pub unsafe extern "C" fn fluidopt_vault_list_json(vault_dir: *const c_char) -> *mut c_char {
    let dir = from_c_str(vault_dir)
        .filter(|s| !s.is_empty())
        .map(PathBuf::from)
        .unwrap_or_else(vault::default_vault_dir);
    into_c_str(vault::list_snapshots_json(&dir))
}

#[no_mangle]
pub extern "C" fn fluidopt_get_timer_resolution_json() -> *mut c_char {
    into_c_str(metrics::get_timer_resolution_json())
}

#[no_mangle]
pub extern "C" fn fluidopt_set_timer_resolution_json(desired_100ns: u32, enable: c_int) -> *mut c_char {
    into_c_str(metrics::set_timer_resolution_json(desired_100ns, enable != 0))
}

#[no_mangle]
pub extern "C" fn fluidopt_get_power_telemetry_json() -> *mut c_char {
    into_c_str(metrics::get_power_telemetry_json())
}

#[no_mangle]
pub unsafe extern "C" fn fluidopt_boost_watched_processes_json(
    exe_names_csv: *const c_char,
    high_priority: c_int,
) -> *mut c_char {
    let csv = from_c_str(exe_names_csv).unwrap_or("");
    into_c_str(metrics::boost_watched_processes_json(csv, high_priority != 0))
}

#[no_mangle]
pub extern "C" fn fluidopt_trim_self_mb() -> f64 {
    metrics::trim_self_working_set_mb()
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::fs;

    #[test]
    fn test_vault_roundtrip_and_tamper_detection() {
        let dir = std::env::temp_dir().join(format!("fluidopt_test_vault_{}", std::process::id()));
        let _ = fs::remove_dir_all(&dir);

        let payload = br#"{"preset":"Safe","tweaks":[{"id":"telemetry_diagtrack","old":"2","new":"4"}]}"#;
        let saved = vault::save_snapshot(&dir, "snap_001", payload).expect("save should succeed");
        assert!(saved.contains("\"ok\":true"));

        let loaded = vault::load_snapshot(&dir, "snap_001").expect("load should succeed");
        assert_eq!(loaded.as_bytes(), payload);

        // Tamper one byte in compressed payload
        let file = dir.join("snap_001.fovault");
        let mut raw = fs::read(&file).unwrap();
        let last = raw.len() - 1;
        raw[last] ^= 0xFF;
        fs::write(&file, &raw).unwrap();

        let tampered = vault::load_snapshot(&dir, "snap_001");
        assert!(tampered.is_err(), "tampered vault file must fail decompression or SHA-256 check");

        let _ = fs::remove_dir_all(&dir);
    }

    #[test]
    fn test_json_escape_handles_controls_and_quotes() {
        assert_eq!(json_escape("a\"b\\c\n"), "\"a\\\"b\\\\c\\n\"");
    }

    #[test]
    fn test_hardware_and_metrics_non_empty() {
        let hw = hardware::probe_hardware_json();
        assert!(hw.contains("\"osBuild\":"));
        let m = metrics::metrics_to_json(&metrics::sample_metrics());
        assert!(m.contains("\"totalRamMb\":"));
    }
}
