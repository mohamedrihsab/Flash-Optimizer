use crate::winapi::*;

pub fn enable_privilege(priv_name: &str) -> bool {
    unsafe {
        let mut token: HANDLE = std::ptr::null_mut();
        if OpenProcessToken(GetCurrentProcess(), TOKEN_ADJUST_PRIVILEGES | TOKEN_QUERY, &mut token) == 0 {
            return false;
        }

        let wide_name = to_wide(priv_name);
        let mut luid = LUID::default();
        if LookupPrivilegeValueW(std::ptr::null(), wide_name.as_ptr(), &mut luid) == 0 {
            CloseHandle(token);
            return false;
        }

        let tp = TOKEN_PRIVILEGES {
            PrivilegeCount: 1,
            Privileges: [LUID_AND_ATTRIBUTES {
                Luid: luid,
                Attributes: SE_PRIVILEGE_ENABLED,
            }],
        };

        let ok = AdjustTokenPrivileges(
            token,
            0,
            &tp,
            std::mem::size_of::<TOKEN_PRIVILEGES>() as DWORD,
            std::ptr::null_mut(),
            std::ptr::null_mut(),
        );
        let err = GetLastError();
        CloseHandle(token);
        ok != 0 && err == 0
    }
}

pub fn enable_all_maintenance_privileges() -> String {
    let privs = [
        "SeBackupPrivilege",
        "SeRestorePrivilege",
        "SeTakeOwnershipPrivilege",
        "SeDebugPrivilege",
        "SeImpersonatePrivilege",
        "SeProfileSingleProcessPrivilege",
    ];
    let mut results = Vec::new();
    for p in privs {
        let ok = enable_privilege(p);
        results.push(format!("{{\"name\":\"{}\",\"enabled\":{}}}", p, ok));
    }
    format!("[{}]", results.join(","))
}

fn find_pid_by_name(target_exe_lower: &str) -> Option<DWORD> {
    unsafe {
        let snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if snap == INVALID_HANDLE_VALUE || snap.is_null() {
            return None;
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
        let mut found = None;
        if Process32FirstW(snap, &mut entry) != 0 {
            loop {
                let name = from_wide_z(&entry.szExeFile).to_ascii_lowercase();
                if name == target_exe_lower {
                    found = Some(entry.th32ProcessID);
                    break;
                }
                if Process32NextW(snap, &mut entry) == 0 {
                    break;
                }
            }
        }
        CloseHandle(snap);
        found
    }
}

fn impersonate_system() -> Result<(), String> {
    let sys_pid = find_pid_by_name("winlogon.exe")
        .or_else(|| find_pid_by_name("lsass.exe"))
        .ok_or_else(|| "Could not find winlogon.exe/lsass.exe for SYSTEM impersonation".to_string())?;

    unsafe {
        let proc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, 0, sys_pid);
        if proc.is_null() {
            return Err(format!("OpenProcess(winlogon) failed: {}", GetLastError()));
        }
        let mut tok: HANDLE = std::ptr::null_mut();
        if OpenProcessToken(proc, TOKEN_DUPLICATE | TOKEN_QUERY, &mut tok) == 0 {
            let err = GetLastError();
            CloseHandle(proc);
            return Err(format!("OpenProcessToken(winlogon) failed: {}", err));
        }
        CloseHandle(proc);

        let mut imp_tok: HANDLE = std::ptr::null_mut();
        // SecurityImpersonation = 2, TokenImpersonation = 2
        if DuplicateTokenEx(tok, TOKEN_ALL_ACCESS, std::ptr::null(), 2, 2, &mut imp_tok) == 0 {
            let err = GetLastError();
            CloseHandle(tok);
            return Err(format!("DuplicateTokenEx(SYSTEM) failed: {}", err));
        }
        CloseHandle(tok);

        let ok = ImpersonateLoggedOnUser(imp_tok);
        let err = GetLastError();
        CloseHandle(imp_tok);
        if ok == 0 {
            return Err(format!("ImpersonateLoggedOnUser(SYSTEM) failed: {}", err));
        }
        Ok(())
    }
}

pub fn run_as_trusted_installer(command_line: &str, timeout_ms: u32) -> Result<u32, String> {
    let _ = enable_privilege("SeDebugPrivilege");
    let _ = enable_privilege("SeImpersonatePrivilege");

    // Step 1: Impersonate SYSTEM so we have full rights to TrustedInstaller's process token
    let impersonated = impersonate_system().is_ok();

    let result = unsafe {
        let scm = OpenSCManagerW(std::ptr::null(), std::ptr::null(), SC_MANAGER_CONNECT);
        if scm.is_null() {
            if impersonated { RevertToSelf(); }
            return Err(format!("OpenSCManagerW failed: {}", GetLastError()));
        }

        let svc_name = to_wide("TrustedInstaller");
        let svc = OpenServiceW(scm, svc_name.as_ptr(), SERVICE_QUERY_STATUS | SERVICE_START);
        if svc.is_null() {
            let err = GetLastError();
            CloseServiceHandle(scm);
            if impersonated { RevertToSelf(); }
            return Err(format!("OpenServiceW(TrustedInstaller) failed: {}", err));
        }

        let _ = StartServiceW(svc, 0, std::ptr::null());

        let mut status = SERVICE_STATUS_PROCESS::default();
        let mut bytes_needed: DWORD = 0;
        let mut ti_pid: DWORD = 0;

        for _ in 0..30 {
            if QueryServiceStatusEx(
                svc,
                0,
                &mut status as *mut SERVICE_STATUS_PROCESS as *mut BYTE,
                std::mem::size_of::<SERVICE_STATUS_PROCESS>() as DWORD,
                &mut bytes_needed,
            ) != 0
                && status.dwCurrentState == 4
                && status.dwProcessId != 0
            {
                ti_pid = status.dwProcessId;
                break;
            }
            std::thread::sleep(std::time::Duration::from_millis(100));
        }

        CloseServiceHandle(svc);
        CloseServiceHandle(scm);

        if ti_pid == 0 {
            if impersonated { RevertToSelf(); }
            return Err("TrustedInstaller service did not reach running state".to_string());
        }

        let ti_proc = OpenProcess(PROCESS_QUERY_LIMITED_INFORMATION, 0, ti_pid);
        if ti_proc.is_null() {
            let err = GetLastError();
            if impersonated { RevertToSelf(); }
            return Err(format!("OpenProcess(TrustedInstaller) failed: {}", err));
        }

        let mut ti_token: HANDLE = std::ptr::null_mut();
        if OpenProcessToken(ti_proc, TOKEN_DUPLICATE | TOKEN_QUERY, &mut ti_token) == 0 {
            let err = GetLastError();
            CloseHandle(ti_proc);
            if impersonated { RevertToSelf(); }
            return Err(format!("OpenProcessToken(TI) failed: {}", err));
        }
        CloseHandle(ti_proc);

        let mut dup_token: HANDLE = std::ptr::null_mut();
        // SecurityImpersonation = 2, TokenPrimary = 1
        if DuplicateTokenEx(ti_token, TOKEN_ALL_ACCESS, std::ptr::null(), 2, 1, &mut dup_token) == 0 {
            let err = GetLastError();
            CloseHandle(ti_token);
            if impersonated { RevertToSelf(); }
            return Err(format!("DuplicateTokenEx failed: {}", err));
        }
        CloseHandle(ti_token);

        let mut cmd_wide = to_wide(command_line);
        let mut si = STARTUPINFOW {
            cb: std::mem::size_of::<STARTUPINFOW>() as DWORD,
            lpReserved: std::ptr::null_mut(),
            lpDesktop: std::ptr::null_mut(),
            lpTitle: std::ptr::null_mut(),
            dwX: 0,
            dwY: 0,
            dwXSize: 0,
            dwYSize: 0,
            dwXCountChars: 0,
            dwYCountChars: 0,
            dwFillAttribute: 0,
            dwFlags: 0x0000_0001, // STARTF_USESHOWWINDOW
            wShowWindow: 0,       // SW_HIDE
            cbReserved2: 0,
            lpReserved2: std::ptr::null_mut(),
            hStdInput: std::ptr::null_mut(),
            hStdOutput: std::ptr::null_mut(),
            hStdError: std::ptr::null_mut(),
        };
        let mut pi = PROCESS_INFORMATION::default();
        // CREATE_NO_WINDOW = 0x0800_0000
        let created = CreateProcessWithTokenW(
            dup_token,
            0,
            std::ptr::null(),
            cmd_wide.as_mut_ptr(),
            0x0800_0000,
            std::ptr::null(),
            std::ptr::null(),
            &mut si,
            &mut pi,
        );
        let create_err = GetLastError();
        CloseHandle(dup_token);
        if impersonated {
            RevertToSelf();
        }

        if created == 0 {
            Err(format!("CreateProcessWithTokenW failed: {}", create_err))
        } else {
            WaitForSingleObject(pi.hProcess, timeout_ms);
            let mut exit_code: DWORD = 1;
            GetExitCodeProcess(pi.hProcess, &mut exit_code);
            CloseHandle(pi.hThread);
            CloseHandle(pi.hProcess);
            Ok(exit_code)
        }
    };

    result
}
