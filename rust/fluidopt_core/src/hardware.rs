use crate::json::json_escape;
use crate::winapi::*;

fn reg_key_has_subkeys(root: HKEY, subkey: &str) -> bool {
    unsafe {
        let mut hkey: HKEY = std::ptr::null_mut();
        let wide = to_wide(subkey);
        if RegOpenKeyExW(root, wide.as_ptr(), 0, KEY_READ, &mut hkey) != 0 {
            return false;
        }
        let mut subkeys: DWORD = 0;
        let ok = RegQueryInfoKeyW(
            hkey,
            std::ptr::null_mut(),
            std::ptr::null_mut(),
            std::ptr::null_mut(),
            &mut subkeys,
            std::ptr::null_mut(),
            std::ptr::null_mut(),
            std::ptr::null_mut(),
            std::ptr::null_mut(),
            std::ptr::null_mut(),
            std::ptr::null_mut(),
            std::ptr::null_mut(),
        );
        RegCloseKey(hkey);
        ok == 0 && subkeys > 0
    }
}

fn reg_key_exists(root: HKEY, subkey: &str) -> bool {
    unsafe {
        let mut hkey: HKEY = std::ptr::null_mut();
        let wide = to_wide(subkey);
        if RegOpenKeyExW(root, wide.as_ptr(), 0, KEY_READ, &mut hkey) == 0 {
            RegCloseKey(hkey);
            true
        } else {
            false
        }
    }
}

fn detect_ssd_os_drive() -> bool {
    unsafe {
        let path = to_wide("\\\\.\\PhysicalDrive0");
        let handle = CreateFileW(
            path.as_ptr(),
            0, // metadata-only query requires 0 access
            FILE_SHARE_READ | FILE_SHARE_WRITE,
            std::ptr::null(),
            OPEN_EXISTING,
            0,
            std::ptr::null_mut(),
        );
        if handle == INVALID_HANDLE_VALUE || handle.is_null() {
            // Fall back to true on modern Win11 unless proven spinning disk
            return true;
        }
        let query = STORAGE_PROPERTY_QUERY {
            PropertyId: 7, // StorageDeviceSeekPenaltyProperty
            QueryType: 0,  // PropertyStandardQuery
            AdditionalParameters: [0],
        };
        let mut desc = DEVICE_SEEK_PENALTY_DESCRIPTOR::default();
        let mut bytes_returned: DWORD = 0;
        let ok = DeviceIoControl(
            handle,
            IOCTL_STORAGE_QUERY_PROPERTY,
            &query as *const _ as *const std::ffi::c_void,
            std::mem::size_of::<STORAGE_PROPERTY_QUERY>() as DWORD,
            &mut desc as *mut _ as *mut std::ffi::c_void,
            std::mem::size_of::<DEVICE_SEEK_PENALTY_DESCRIPTOR>() as DWORD,
            &mut bytes_returned,
            std::ptr::null_mut(),
        );
        CloseHandle(handle);
        if ok != 0 {
            desc.IncursSeekPenalty == 0
        } else {
            true
        }
    }
}

pub fn probe_hardware_json() -> String {
    let mut power = SYSTEM_POWER_STATUS::default();
    unsafe {
        GetSystemPowerStatus(&mut power);
    }
    let has_battery = power.BatteryFlag != 128 && power.BatteryFlag != 255;
    let on_ac_power = power.ACLineStatus == 1;

    let mut os = OSVERSIONINFOEXW {
        dwOSVersionInfoSize: std::mem::size_of::<OSVERSIONINFOEXW>() as DWORD,
        dwMajorVersion: 0,
        dwMinorVersion: 0,
        dwBuildNumber: 0,
        dwPlatformId: 0,
        szCSDVersion: [0; 128],
        wServicePackMajor: 0,
        wServicePackMinor: 0,
        wSuiteMask: 0,
        wProductType: 0,
        wReserved: 0,
    };
    unsafe {
        RtlGetVersion(&mut os);
    }
    let is_windows_11 = os.dwMajorVersion >= 10 && os.dwBuildNumber >= 22000;
    let is_ssd = detect_ssd_os_drive();

    let has_printers = reg_key_has_subkeys(
        HKEY_LOCAL_MACHINE,
        "SYSTEM\\CurrentControlSet\\Control\\Print\\Printers",
    );
    let has_xbox_services = reg_key_exists(
        HKEY_LOCAL_MACHINE,
        "SYSTEM\\CurrentControlSet\\Services\\XblAuthManager",
    );
    let has_onedrive = reg_key_exists(
        HKEY_CURRENT_USER,
        "Software\\Microsoft\\OneDrive",
    );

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
    let total_ram_gb = (mem.ullTotalPhys as f64 / (1024.0 * 1024.0 * 1024.0)).round() as u64;

    let mut sys_info = SYSTEM_INFO::default();
    unsafe {
        GetSystemInfo(&mut sys_info);
    }

    let win_release = match os.dwBuildNumber {
        b if b >= 26100 => "Windows 11 24H2+",
        b if b >= 22631 => "Windows 11 23H2",
        b if b >= 22621 => "Windows 11 22H2",
        b if b >= 22000 => "Windows 11 21H2",
        _ => "Windows 10 / Legacy",
    };

    format!(
        "{{\"hasBattery\":{},\"onAcPower\":{},\"isSsdOsDrive\":{},\"osMajor\":{},\"osBuild\":{},\"isWindows11\":{},\"windowsRelease\":{},\"totalRamGb\":{},\"logicalCores\":{},\"hasPrinters\":{},\"hasXboxServices\":{},\"hasOneDrive\":{}}}",
        has_battery,
        on_ac_power,
        is_ssd,
        os.dwMajorVersion,
        os.dwBuildNumber,
        is_windows_11,
        json_escape(win_release),
        total_ram_gb,
        sys_info.dwNumberOfProcessors,
        has_printers,
        has_xbox_services,
        has_onedrive
    )
}
