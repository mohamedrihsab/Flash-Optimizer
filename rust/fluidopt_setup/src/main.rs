#![allow(non_camel_case_types, non_snake_case, dead_code)]

use std::env;
use std::ffi::c_void;
use std::fs;
use std::mem::{size_of, zeroed};
use std::os::windows::process::CommandExt;
use std::path::{Path, PathBuf};
use std::process::Command;
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::{Mutex, OnceLock};
use std::thread;

type BOOL = i32;
type DWORD = u32;
type UINT = u32;
type WPARAM = usize;
type LPARAM = isize;
type LRESULT = isize;
type HWND = *mut c_void;
type HINSTANCE = *mut c_void;
type HMENU = *mut c_void;
type HDC = *mut c_void;
type HBRUSH = *mut c_void;
type HPEN = *mut c_void;
type HFONT = *mut c_void;
type HICON = *mut c_void;
type HCURSOR = *mut c_void;
type HGDIOBJ = *mut c_void;
type HKEY = *mut c_void;
type HRGN = *mut c_void;
type ATOM = u16;
type DECOMPRESSOR_HANDLE = *mut c_void;

const COMPRESS_ALGORITHM_XPRESS_HUFF: DWORD = 3;
const CREATE_NO_WINDOW: u32 = 0x0800_0000;

const HKEY_LOCAL_MACHINE: HKEY = -2147483646i32 as isize as HKEY;
const KEY_WRITE: DWORD = 0x20006;
const REG_SZ: DWORD = 1;
const REG_DWORD: DWORD = 4;

const CS_HREDRAW: UINT = 0x0002;
const CS_VREDRAW: UINT = 0x0001;

const WS_OVERLAPPED: DWORD = 0x0000_0000;
const WS_CAPTION: DWORD = 0x00C0_0000;
const WS_SYSMENU: DWORD = 0x0008_0000;
const WS_MINIMIZEBOX: DWORD = 0x0002_0000;
const WS_VISIBLE: DWORD = 0x1000_0000;
const WS_CHILD: DWORD = 0x4000_0000;
const WS_TABSTOP: DWORD = 0x0001_0000;
const WS_BORDER: DWORD = 0x0080_0000;
const WS_EX_CLIENTEDGE: DWORD = 0x0000_0200;

const BS_AUTOCHECKBOX: DWORD = 0x0000_0003;
const BS_OWNERDRAW: DWORD = 0x0000_000B;
const ES_AUTOHSCROLL: DWORD = 0x0000_0080;

const BM_GETCHECK: UINT = 0x00F0;
const BM_SETCHECK: UINT = 0x00F1;
const BST_CHECKED: WPARAM = 1;

const WM_CREATE: UINT = 0x0001;
const WM_DESTROY: UINT = 0x0002;
const WM_PAINT: UINT = 0x000F;
const WM_CLOSE: UINT = 0x0010;
const WM_SETFONT: UINT = 0x0030;
const WM_DRAWITEM: UINT = 0x002B;
const WM_COMMAND: UINT = 0x0111;
const WM_CTLCOLOREDIT: UINT = 0x0133;
const WM_CTLCOLORBTN: UINT = 0x0135;
const WM_CTLCOLORSTATIC: UINT = 0x0138;
const WM_APP_PROGRESS: UINT = 0x8001;
const WM_APP_DONE: UINT = 0x8002;

const SW_SHOW: i32 = 5;
const SM_CXSCREEN: i32 = 0;
const SM_CYSCREEN: i32 = 1;
const TRANSPARENT: i32 = 1;
const OPAQUE: i32 = 2;

const DT_LEFT: UINT = 0x0000;
const DT_CENTER: UINT = 0x0001;
const DT_VCENTER: UINT = 0x0004;
const DT_SINGLELINE: UINT = 0x0020;
const DT_END_ELLIPSIS: UINT = 0x0000_8000;
const DT_NOPREFIX: UINT = 0x0000_0800;

const MB_OK: UINT = 0x0000_0000;
const MB_YESNO: UINT = 0x0000_0004;
const MB_ICONERROR: UINT = 0x0000_0010;
const MB_ICONINFORMATION: UINT = 0x0000_0040;
const IDYES: i32 = 6;

const IDC_ARROW: *const u16 = 32512usize as *const u16;
const PS_SOLID: i32 = 0;

const DWMWA_USE_IMMERSIVE_DARK_MODE: DWORD = 20;
const DWMWA_WINDOW_CORNER_PREFERENCE: DWORD = 33;
const DWMWA_BORDER_COLOR: DWORD = 34;
const DWMWA_CAPTION_COLOR: DWORD = 35;
const DWMWCP_ROUND: DWORD = 2;

const BIF_RETURNONLYFSDIRS: DWORD = 0x0000_0001;
const BIF_EDITBOX: DWORD = 0x0000_0010;
const BIF_NEWDIALOGSTYLE: DWORD = 0x0000_0040;
const COINIT_APARTMENTTHREADED: DWORD = 0x2;

// Color palette (Win32 COLORREF = 0x00BBGGRR)
const CLR_BG: DWORD = 0x001D110A;         // #0A111D
const CLR_CARD: DWORD = 0x002F1D11;       // #111D2F
const CLR_CARD_BORDER: DWORD = 0x006E482A; // #2A486E
const CLR_EDIT_BG: DWORD = 0x0024150B;    // #0B1524
const CLR_TEXT: DWORD = 0x00FFF7F2;       // #F2F7FF
const CLR_MUTED: DWORD = 0x00D2B598;      // #98B5D2
const CLR_ACCENT: DWORD = 0x00FFC625;     // #25C6FF
const CLR_ACCENT_DARK: DWORD = 0x008A5A0F;// #0F5A8A
const CLR_BTN_SEC: DWORD = 0x00442B1A;    // #1A2B44
const CLR_BTN_SEC_TXT: DWORD = 0x00F6EAD9;
const CLR_TRACK: DWORD = 0x003B2415;      // #15243B
const CLR_GREEN: DWORD = 0x009EE638;      // #38E69E
const CLR_ERR: DWORD = 0x00716BFF;        // #FF6B71

// Control IDs
const ID_EDIT_PATH: i32 = 101;
const ID_BTN_BROWSE: i32 = 102;
const ID_CHK_STARTMENU: i32 = 103;
const ID_CHK_DESKTOP: i32 = 104;
const ID_CHK_DRIFTGUARD: i32 = 105;
const ID_CHK_LAUNCH: i32 = 106;
const ID_BTN_PRIMARY: i32 = 107;
const ID_BTN_CANCEL: i32 = 108;
const ID_CHK_DELVAULT: i32 = 109;

#[repr(C)]
#[derive(Clone, Copy)]
struct RECT {
    left: i32,
    top: i32,
    right: i32,
    bottom: i32,
}

#[repr(C)]
struct PAINTSTRUCT {
    hdc: HDC,
    fErase: BOOL,
    rcPaint: RECT,
    fRestore: BOOL,
    fIncUpdate: BOOL,
    rgbReserved: [u8; 32],
}

#[repr(C)]
struct POINT {
    x: i32,
    y: i32,
}

#[repr(C)]
struct MSG {
    hwnd: HWND,
    message: UINT,
    wParam: WPARAM,
    lParam: LPARAM,
    time: DWORD,
    pt: POINT,
}

#[repr(C)]
struct WNDCLASSEXW {
    cbSize: UINT,
    style: UINT,
    lpfnWndProc: Option<unsafe extern "system" fn(HWND, UINT, WPARAM, LPARAM) -> LRESULT>,
    cbClsExtra: i32,
    cbWndExtra: i32,
    hInstance: HINSTANCE,
    hIcon: HICON,
    hCursor: HCURSOR,
    hbrBackground: HBRUSH,
    lpszMenuName: *const u16,
    lpszClassName: *const u16,
    hIconSm: HICON,
}

#[repr(C)]
struct DRAWITEMSTRUCT {
    CtlType: UINT,
    CtlID: UINT,
    itemID: UINT,
    itemAction: UINT,
    itemState: UINT,
    hwndItem: HWND,
    hDC: HDC,
    rcItem: RECT,
    itemData: usize,
}

#[repr(C)]
struct BROWSEINFOW {
    hwndOwner: HWND,
    pidlRoot: *const c_void,
    pszDisplayName: *mut u16,
    lpszTitle: *const u16,
    ulFlags: DWORD,
    lpfn: *const c_void,
    lParam: LPARAM,
    iImage: i32,
}

#[link(name = "user32")]
extern "system" {
    fn MessageBoxW(hWnd: HWND, lpText: *const u16, lpCaption: *const u16, uType: UINT) -> i32;
    fn RegisterClassExW(lpwcx: *const WNDCLASSEXW) -> ATOM;
    fn CreateWindowExW(
        dwExStyle: DWORD,
        lpClassName: *const u16,
        lpWindowName: *const u16,
        dwStyle: DWORD,
        X: i32,
        Y: i32,
        nWidth: i32,
        nHeight: i32,
        hWndParent: HWND,
        hMenu: HMENU,
        hInstance: HINSTANCE,
        lpParam: *const c_void,
    ) -> HWND;
    fn DefWindowProcW(hWnd: HWND, Msg: UINT, wParam: WPARAM, lParam: LPARAM) -> LRESULT;
    fn GetMessageW(lpMsg: *mut MSG, hWnd: HWND, wMsgFilterMin: UINT, wMsgFilterMax: UINT) -> BOOL;
    fn TranslateMessage(lpMsg: *const MSG) -> BOOL;
    fn DispatchMessageW(lpMsg: *const MSG) -> LRESULT;
    fn IsDialogMessageW(hDlg: HWND, lpMsg: *const MSG) -> BOOL;
    fn PostQuitMessage(nExitCode: i32);
    fn PostMessageW(hWnd: HWND, Msg: UINT, wParam: WPARAM, lParam: LPARAM) -> BOOL;
    fn SendMessageW(hWnd: HWND, Msg: UINT, wParam: WPARAM, lParam: LPARAM) -> LRESULT;
    fn DestroyWindow(hWnd: HWND) -> BOOL;
    fn ShowWindow(hWnd: HWND, nCmdShow: i32) -> BOOL;
    fn UpdateWindow(hWnd: HWND) -> BOOL;
    fn SetWindowTextW(hWnd: HWND, lpString: *const u16) -> BOOL;
    fn GetWindowTextW(hWnd: HWND, lpString: *mut u16, nMaxCount: i32) -> i32;
    fn GetWindowTextLengthW(hWnd: HWND) -> i32;
    fn EnableWindow(hWnd: HWND, bEnable: BOOL) -> BOOL;
    fn GetSystemMetrics(nIndex: i32) -> i32;
    fn InvalidateRect(hWnd: HWND, lpRect: *const RECT, bErase: BOOL) -> BOOL;
    fn BeginPaint(hWnd: HWND, lpPaint: *mut PAINTSTRUCT) -> HDC;
    fn EndPaint(hWnd: HWND, lpPaint: *const PAINTSTRUCT) -> BOOL;
    fn FillRect(hDC: HDC, lprc: *const RECT, hbr: HBRUSH) -> i32;
    fn DrawTextW(hDC: HDC, lpchText: *const u16, cchText: i32, lprc: *mut RECT, format: UINT) -> i32;
    fn GetClientRect(hWnd: HWND, lpRect: *mut RECT) -> BOOL;
    fn LoadCursorW(hInstance: HINSTANCE, lpCursorName: *const u16) -> HCURSOR;
}

#[link(name = "gdi32")]
extern "system" {
    fn CreateSolidBrush(color: DWORD) -> HBRUSH;
    fn DeleteObject(ho: HGDIOBJ) -> BOOL;
    fn CreateFontW(
        cHeight: i32,
        cWidth: i32,
        cEscapement: i32,
        cOrientation: i32,
        cWeight: i32,
        bItalic: DWORD,
        bUnderline: DWORD,
        bStrikeOut: DWORD,
        iCharSet: DWORD,
        iOutPrecision: DWORD,
        iClipPrecision: DWORD,
        iQuality: DWORD,
        iPitchAndFamily: DWORD,
        pszFaceName: *const u16,
    ) -> HFONT;
    fn SetTextColor(hdc: HDC, color: DWORD) -> DWORD;
    fn SetBkColor(hdc: HDC, color: DWORD) -> DWORD;
    fn SetBkMode(hdc: HDC, mode: i32) -> i32;
    fn CreatePen(iStyle: i32, cWidth: i32, color: DWORD) -> HPEN;
    fn SelectObject(hdc: HDC, h: HGDIOBJ) -> HGDIOBJ;
    fn RoundRect(hdc: HDC, left: i32, top: i32, right: i32, bottom: i32, width: i32, height: i32) -> BOOL;
    fn CreateRoundRectRgn(x1: i32, y1: i32, x2: i32, y2: i32, w: i32, h: i32) -> HRGN;
}

#[link(name = "kernel32")]
extern "system" {
    fn GetModuleHandleW(lpModuleName: *const u16) -> HINSTANCE;
}

#[link(name = "shell32")]
extern "system" {
    fn SHBrowseForFolderW(lpbi: *mut BROWSEINFOW) -> *mut c_void;
    fn SHGetPathFromIDListW(pidl: *const c_void, pszPath: *mut u16) -> BOOL;
    fn ShellExecuteW(
        hwnd: HWND,
        lpOperation: *const u16,
        lpFile: *const u16,
        lpParameters: *const u16,
        lpDirectory: *const u16,
        nShowCmd: i32,
    ) -> *mut c_void;
}

#[link(name = "ole32")]
extern "system" {
    fn CoInitializeEx(pvReserved: *mut c_void, dwCoInit: DWORD) -> i32;
    fn CoTaskMemFree(pv: *mut c_void);
    fn CoUninitialize();
}

#[link(name = "dwmapi")]
extern "system" {
    fn DwmSetWindowAttribute(
        hwnd: HWND,
        dwAttribute: DWORD,
        pvAttribute: *const c_void,
        cbAttribute: DWORD,
    ) -> i32;
}

#[link(name = "cabinet")]
extern "system" {
    fn CreateDecompressor(
        Algorithm: DWORD,
        AllocationRoutines: *const c_void,
        DecompressorHandle: *mut DECOMPRESSOR_HANDLE,
    ) -> BOOL;
    fn Decompress(
        DecompressorHandle: DECOMPRESSOR_HANDLE,
        CompressedData: *const c_void,
        CompressedDataSize: usize,
        UncompressedBuffer: *mut c_void,
        UncompressedBufferSize: usize,
        UncompressedDataSize: *mut usize,
    ) -> BOOL;
    fn CloseDecompressor(DecompressorHandle: DECOMPRESSOR_HANDLE) -> BOOL;
}

#[link(name = "advapi32")]
extern "system" {
    fn RegCreateKeyExW(
        hKey: HKEY,
        lpSubKey: *const u16,
        Reserved: DWORD,
        lpClass: *const u16,
        dwOptions: DWORD,
        samDesired: DWORD,
        lpSecurityAttributes: *const c_void,
        phkResult: *mut HKEY,
        lpdwDisposition: *mut DWORD,
    ) -> i32;
    fn RegSetValueExW(
        hKey: HKEY,
        lpValueName: *const u16,
        Reserved: DWORD,
        dwType: DWORD,
        lpData: *const u8,
        cbData: DWORD,
    ) -> i32;
    fn RegCloseKey(hKey: HKEY) -> i32;
    fn RegDeleteTreeW(hKey: HKEY, lpSubKey: *const u16) -> i32;
}

static PAYLOAD: &[u8] = include_bytes!("../payload.bin");

#[derive(Clone)]
struct ProgressState {
    percent: i32,
    status: String,
    is_error: bool,
}

static PROGRESS_STATE: Mutex<Option<ProgressState>> = Mutex::new(None);
static INSTALLED_EXE: Mutex<Option<PathBuf>> = Mutex::new(None);
static IS_WORKING: AtomicBool = AtomicBool::new(false);
static IS_FINISHED: AtomicBool = AtomicBool::new(false);
static HAS_ERROR: AtomicBool = AtomicBool::new(false);
static UNINSTALL_MODE: AtomicBool = AtomicBool::new(false);

struct UiHandles {
    hwnd: HWND,
    edit_path: HWND,
    btn_browse: HWND,
    chk_startmenu: HWND,
    chk_desktop: HWND,
    chk_drift: HWND,
    chk_launch: HWND,
    chk_delvault: HWND,
    btn_primary: HWND,
    btn_cancel: HWND,
    font_title: HFONT,
    font_sub: HFONT,
    font_body: HFONT,
    font_bold: HFONT,
    br_bg: HBRUSH,
    br_card: HBRUSH,
    br_edit: HBRUSH,
    br_track: HBRUSH,
    br_accent: HBRUSH,
    br_btn_sec: HBRUSH,
    br_green: HBRUSH,
    br_err: HBRUSH,
}

struct SendUi(UiHandles);
unsafe impl Send for SendUi {}
unsafe impl Sync for SendUi {}

static UI: OnceLock<SendUi> = OnceLock::new();

fn get_ui() -> Option<&'static UiHandles> {
    UI.get().map(|u| &u.0)
}

fn wide(s: &str) -> Vec<u16> {
    s.encode_utf16().chain(std::iter::once(0)).collect()
}

fn from_wide(buf: &[u16]) -> String {
    let end = buf.iter().position(|&c| c == 0).unwrap_or(buf.len());
    String::from_utf16_lossy(&buf[..end])
}

fn get_hwnd_text(hwnd: HWND) -> String {
    unsafe {
        let len = GetWindowTextLengthW(hwnd);
        if len <= 0 {
            return String::new();
        }
        let mut buf = vec![0u16; (len + 1) as usize];
        GetWindowTextW(hwnd, buf.as_mut_ptr(), len + 1);
        from_wide(&buf)
    }
}

fn is_checked(hwnd: HWND) -> bool {
    unsafe { SendMessageW(hwnd, BM_GETCHECK, 0, 0) as usize == BST_CHECKED }
}

fn msgbox(text: &str, title: &str, flags: UINT) -> i32 {
    let t = wide(text);
    let c = wide(title);
    unsafe { MessageBoxW(std::ptr::null_mut(), t.as_ptr(), c.as_ptr(), flags) }
}

fn set_progress(hwnd: HWND, percent: i32, status: &str, is_error: bool) {
    if let Ok(mut guard) = PROGRESS_STATE.lock() {
        *guard = Some(ProgressState {
            percent: percent.clamp(0, 100),
            status: status.to_string(),
            is_error,
        });
    }
    if !hwnd.is_null() {
        unsafe {
            PostMessageW(hwnd, WM_APP_PROGRESS, percent as WPARAM, 0);
        }
    }
}

fn decompress_bytes(comp: &[u8], expected_len: usize) -> Result<Vec<u8>, String> {
    if expected_len == 0 {
        return Ok(Vec::new());
    }
    unsafe {
        let mut h: DECOMPRESSOR_HANDLE = std::ptr::null_mut();
        if CreateDecompressor(COMPRESS_ALGORITHM_XPRESS_HUFF, std::ptr::null(), &mut h) == 0 {
            return Err("CreateDecompressor failed".into());
        }
        let mut out = vec![0u8; expected_len];
        let mut out_len: usize = 0;
        let ok = Decompress(
            h,
            comp.as_ptr() as *const c_void,
            comp.len(),
            out.as_mut_ptr() as *mut c_void,
            out.len(),
            &mut out_len,
        );
        CloseDecompressor(h);
        if ok == 0 || out_len != expected_len {
            return Err(format!("Decompress failed (expected {expected_len}, got {out_len})"));
        }
        Ok(out)
    }
}

fn read_u16(slice: &[u8], off: &mut usize) -> u16 {
    let v = u16::from_le_bytes(slice[*off..*off + 2].try_into().unwrap());
    *off += 2;
    v
}

fn read_u32(slice: &[u8], off: &mut usize) -> u32 {
    let v = u32::from_le_bytes(slice[*off..*off + 4].try_into().unwrap());
    *off += 4;
    v
}

fn read_u64(slice: &[u8], off: &mut usize) -> u64 {
    let v = u64::from_le_bytes(slice[*off..*off + 8].try_into().unwrap());
    *off += 8;
    v
}

fn kill_running_app() {
    for exe in ["FlashOptimizer.exe", "FluidOpt.exe"] {
        let _ = Command::new("taskkill.exe")
            .args(["/F", "/IM", exe, "/T"])
            .creation_flags(CREATE_NO_WINDOW)
            .output();
    }
    thread::sleep(std::time::Duration::from_millis(250));
}

fn extract_payload(target_dir: &Path, hwnd: HWND) -> Result<usize, String> {
    if PAYLOAD.len() < 8 || &PAYLOAD[0..4] != b"FLPK" {
        return Err("Invalid installer payload header".into());
    }
    let mut off = 4;
    let count = read_u32(PAYLOAD, &mut off) as usize;
    fs::create_dir_all(target_dir).map_err(|e| format!("Cannot create folder: {e}"))?;

    let mut total_bytes = 0usize;
    for i in 0..count {
        let name_len = read_u16(PAYLOAD, &mut off) as usize;
        let name = std::str::from_utf8(&PAYLOAD[off..off + name_len])
            .map_err(|e| e.to_string())?
            .to_string();
        off += name_len;
        let raw_len = read_u64(PAYLOAD, &mut off) as usize;
        let comp_len = read_u64(PAYLOAD, &mut off) as usize;
        let comp = &PAYLOAD[off..off + comp_len];
        off += comp_len;

        let pct = 10 + ((i * 65) / count.max(1)) as i32;
        set_progress(hwnd, pct, &format!("Extracting {name} ({}/{count})...", i + 1), false);

        let raw = decompress_bytes(comp, raw_len)?;
        total_bytes += raw.len();
        let dest = target_dir.join(&name);
        fs::write(&dest, &raw).map_err(|e| format!("Failed writing {name}: {e}"))?;
    }
    Ok(total_bytes)
}

fn reg_set_sz(hkey: HKEY, name: &str, value: &str) {
    let n = wide(name);
    let v = wide(value);
    unsafe {
        RegSetValueExW(
            hkey,
            n.as_ptr(),
            0,
            REG_SZ,
            v.as_ptr() as *const u8,
            (v.len() * 2) as DWORD,
        );
    }
}

fn reg_set_dword(hkey: HKEY, name: &str, value: u32) {
    let n = wide(name);
    let bytes = value.to_le_bytes();
    unsafe {
        RegSetValueExW(hkey, n.as_ptr(), 0, REG_DWORD, bytes.as_ptr(), 4);
    }
}

fn write_uninstall_registry(install_dir: &Path, uninstaller_exe: &Path, total_kb: u32) -> Result<(), String> {
    let subkey = wide(r"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\FlashOptimizer");
    unsafe {
        let mut hkey: HKEY = std::ptr::null_mut();
        let mut disp: DWORD = 0;
        let rc = RegCreateKeyExW(
            HKEY_LOCAL_MACHINE,
            subkey.as_ptr(),
            0,
            std::ptr::null(),
            0,
            KEY_WRITE,
            std::ptr::null(),
            &mut hkey,
            &mut disp,
        );
        if rc != 0 {
            return Err(format!("Registry write failed (code {rc})"));
        }
        reg_set_sz(hkey, "DisplayName", "Flash Optimizer");
        reg_set_sz(hkey, "DisplayVersion", "1.0.0");
        reg_set_sz(hkey, "Publisher", "Mohamed Rihsab");
        reg_set_sz(hkey, "InstallLocation", &install_dir.to_string_lossy());
        reg_set_sz(
            hkey,
            "UninstallString",
            &format!("\"{}\" --uninstall", uninstaller_exe.to_string_lossy()),
        );
        reg_set_sz(
            hkey,
            "DisplayIcon",
            &install_dir.join("FlashOptimizer.exe").to_string_lossy(),
        );
        reg_set_dword(hkey, "NoModify", 1);
        reg_set_dword(hkey, "NoRepair", 1);
        reg_set_dword(hkey, "EstimatedSize", total_kb);
        RegCloseKey(hkey);
    }
    Ok(())
}

fn create_shortcut(shortcut_path: &Path, target_exe: &Path, working_dir: &Path) {
    if let Some(parent) = shortcut_path.parent() {
        let _ = fs::create_dir_all(parent);
    }
    let lnk = shortcut_path.to_string_lossy().replace('\'', "''");
    let exe = target_exe.to_string_lossy().replace('\'', "''");
    let dir = working_dir.to_string_lossy().replace('\'', "''");
    let script = format!(
        "$ws = New-Object -ComObject WScript.Shell; $s = $ws.CreateShortcut('{lnk}'); $s.TargetPath = '{exe}'; $s.WorkingDirectory = '{dir}'; $s.Description = 'Flash Optimizer — Zero Bloat. Pure Speed.'; $s.Save()"
    );
    let _ = Command::new("powershell.exe")
        .args(["-NoProfile", "-ExecutionPolicy", "Bypass", "-Command", &script])
        .creation_flags(CREATE_NO_WINDOW)
        .output();
}

fn default_install_dir() -> PathBuf {
    let pf = env::var("ProgramFiles").unwrap_or_else(|_| r"C:\Program Files".to_string());
    PathBuf::from(pf).join("Flash Optimizer")
}

struct InstallOptions {
    target_dir: PathBuf,
    create_startmenu: bool,
    create_desktop: bool,
    enable_drift_guard: bool,
}

fn perform_install(opts: &InstallOptions, hwnd: HWND) -> Result<PathBuf, String> {
    set_progress(hwnd, 4, "Closing any running Flash Optimizer instance...", false);
    kill_running_app();

    let total_bytes = extract_payload(&opts.target_dir, hwnd)?;

    set_progress(hwnd, 80, "Installing uninstaller & Apps & Features entry...", false);
    let self_exe = env::current_exe().map_err(|e| e.to_string())?;
    let uninstaller = opts.target_dir.join("Uninstall.exe");
    if self_exe != uninstaller {
        fs::copy(&self_exe, &uninstaller)
            .map_err(|e| format!("Failed copying Uninstall.exe: {e}"))?;
    }

    let kb = ((total_bytes / 1024).max(1024)) as u32;
    write_uninstall_registry(&opts.target_dir, &uninstaller, kb)?;

    let main_exe = opts.target_dir.join("FlashOptimizer.exe");

    if opts.create_startmenu {
        set_progress(hwnd, 87, "Creating Start Menu shortcut...", false);
        let prog_data = env::var("ProgramData").unwrap_or_else(|_| r"C:\ProgramData".into());
        let sm_dir = PathBuf::from(prog_data).join(r"Microsoft\Windows\Start Menu\Programs\Flash Optimizer");
        create_shortcut(&sm_dir.join("Flash Optimizer.lnk"), &main_exe, &opts.target_dir);
    }

    if opts.create_desktop {
        set_progress(hwnd, 92, "Creating Desktop shortcut...", false);
        let desktop_dir = env::var("PUBLIC")
            .map(|p| PathBuf::from(p).join("Desktop"))
            .unwrap_or_else(|_| PathBuf::from(r"C:\Users\Public\Desktop"));
        create_shortcut(&desktop_dir.join("Flash Optimizer.lnk"), &main_exe, &opts.target_dir);
    }

    if opts.enable_drift_guard {
        set_progress(hwnd, 96, "Registering Weekly Drift Guard task...", false);
        let cli_exe = opts.target_dir.join("flashopt-cli.exe");
        let cmd_tr = format!("\"{}\" status", cli_exe.to_string_lossy());
        let _ = Command::new("schtasks.exe")
            .args([
                "/Create",
                "/TN",
                "FlashOptimizerDriftGuard",
                "/SC",
                "WEEKLY",
                "/RL",
                "HIGHEST",
                "/TR",
                &cmd_tr,
                "/F",
            ])
            .creation_flags(CREATE_NO_WINDOW)
            .output();
    }

    set_progress(hwnd, 100, "Installation complete! Zero Bloat. Pure Speed.", false);
    Ok(main_exe)
}

fn perform_uninstall(delete_vault: bool, hwnd: HWND) -> Result<(), String> {
    set_progress(hwnd, 12, "Stopping Flash Optimizer processes...", false);
    kill_running_app();

    set_progress(hwnd, 30, "Removing scheduled tasks...", false);
    for task in ["FlashOptimizerDriftGuard", "FluidOptDriftGuard"] {
        let _ = Command::new("schtasks.exe")
            .args(["/Delete", "/TN", task, "/F"])
            .creation_flags(CREATE_NO_WINDOW)
            .output();
    }

    set_progress(hwnd, 48, "Removing shortcuts...", false);
    let prog_data = env::var("ProgramData").unwrap_or_else(|_| r"C:\ProgramData".into());
    let _ = fs::remove_dir_all(
        PathBuf::from(&prog_data).join(r"Microsoft\Windows\Start Menu\Programs\Flash Optimizer"),
    );
    if let Ok(pub_dir) = env::var("PUBLIC") {
        let _ = fs::remove_file(PathBuf::from(pub_dir).join(r"Desktop\Flash Optimizer.lnk"));
    }
    if let Ok(user_dir) = env::var("USERPROFILE") {
        let _ = fs::remove_file(PathBuf::from(user_dir).join(r"Desktop\Flash Optimizer.lnk"));
    }

    set_progress(hwnd, 68, "Removing Windows Uninstall registration...", false);
    unsafe {
        let subkey = wide(r"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\FlashOptimizer");
        RegDeleteTreeW(HKEY_LOCAL_MACHINE, subkey.as_ptr());
        let legacy_subkey = wide(r"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\FluidOpt");
        RegDeleteTreeW(HKEY_LOCAL_MACHINE, legacy_subkey.as_ptr());
    }

    if delete_vault {
        set_progress(hwnd, 80, "Deleting saved Backup Vault...", false);
        let _ = fs::remove_dir_all(PathBuf::from(&prog_data).join("FlashOptimizer"));
    }

    set_progress(hwnd, 90, "Cleaning application binaries...", false);
    let install_dir = env::current_exe()
        .ok()
        .and_then(|p| p.parent().map(|x| x.to_path_buf()))
        .unwrap_or_else(default_install_dir);

    for f in [
        "FlashOptimizer.exe",
        "FlashOptimizer.dll",
        "FlashOptimizer.runtimeconfig.json",
        "FlashOptimizer.deps.json",
        "FluidOpt.Core.dll",
        "fluidopt_core.dll",
        "flashopt-cli.exe",
        "flash_optimizer.ico",
    ] {
        let _ = fs::remove_file(install_dir.join(f));
    }

    let dir_str = install_dir.to_string_lossy().replace('"', "");
    let _ = Command::new("cmd.exe")
        .args([
            "/C",
            &format!("ping 127.0.0.1 -n 2 > nul & rd /s /q \"{dir_str}\""),
        ])
        .creation_flags(CREATE_NO_WINDOW)
        .spawn();

    set_progress(hwnd, 100, "Flash Optimizer uninstalled cleanly.", false);
    Ok(())
}

fn browse_folder(owner: HWND, current: &str) -> Option<PathBuf> {
    unsafe {
        CoInitializeEx(std::ptr::null_mut(), COINIT_APARTMENTTHREADED);
        let mut display = [0u16; 260];
        let title = wide("Choose folder to install Flash Optimizer:");
        let mut bi = BROWSEINFOW {
            hwndOwner: owner,
            pidlRoot: std::ptr::null(),
            pszDisplayName: display.as_mut_ptr(),
            lpszTitle: title.as_ptr(),
            ulFlags: BIF_RETURNONLYFSDIRS | BIF_NEWDIALOGSTYLE | BIF_EDITBOX,
            lpfn: std::ptr::null(),
            lParam: 0,
            iImage: 0,
        };
        let pidl = SHBrowseForFolderW(&mut bi);
        let mut result = None;
        if !pidl.is_null() {
            let mut path_buf = [0u16; 260];
            if SHGetPathFromIDListW(pidl, path_buf.as_mut_ptr()) != 0 {
                let picked = from_wide(&path_buf);
                if !picked.is_empty() {
                    let mut p = PathBuf::from(&picked);
                    let tail = p
                        .file_name()
                        .and_then(|s| s.to_str())
                        .unwrap_or("")
                        .to_ascii_lowercase();
                    if tail != "flash optimizer" {
                        p = p.join("Flash Optimizer");
                    }
                    result = Some(p);
                }
            }
            CoTaskMemFree(pidl);
        }
        CoUninitialize();
        let _ = current;
        result
    }
}

fn launch_exe(exe: &Path) {
    let op = wide("open");
    let file = wide(&exe.to_string_lossy());
    let dir = exe
        .parent()
        .map(|p| wide(&p.to_string_lossy()))
        .unwrap_or_else(|| wide(""));
    unsafe {
        ShellExecuteW(
            std::ptr::null_mut(),
            op.as_ptr(),
            file.as_ptr(),
            std::ptr::null(),
            dir.as_ptr(),
            SW_SHOW,
        );
    }
}

fn make_font(height: i32, weight: i32) -> HFONT {
    let face = wide("Segoe UI");
    unsafe {
        CreateFontW(
            height, 0, 0, 0, weight, 0, 0, 0, 1, 0, 0, 5, 0, face.as_ptr(),
        )
    }
}

unsafe fn set_ctrl_font(ctrl: HWND, font: HFONT) {
    SendMessageW(ctrl, WM_SETFONT, font as WPARAM, 1);
}

unsafe fn create_ctrl(
    class_name: &str,
    text: &str,
    style: DWORD,
    ex_style: DWORD,
    x: i32,
    y: i32,
    w: i32,
    h: i32,
    parent: HWND,
    id: i32,
    inst: HINSTANCE,
    font: HFONT,
) -> HWND {
    let cls = wide(class_name);
    let txt = wide(text);
    let ctrl = CreateWindowExW(
        ex_style,
        cls.as_ptr(),
        txt.as_ptr(),
        WS_CHILD | WS_VISIBLE | style,
        x,
        y,
        w,
        h,
        parent,
        id as isize as HMENU,
        inst,
        std::ptr::null(),
    );
    set_ctrl_font(ctrl, font);
    ctrl
}

unsafe fn draw_rounded_card(hdc: HDC, l: i32, t: i32, r: i32, b: i32, fill: HBRUSH, border_clr: DWORD) {
    let pen = CreatePen(PS_SOLID, 1, border_clr);
    let old_pen = SelectObject(hdc, pen as HGDIOBJ);
    let old_br = SelectObject(hdc, fill as HGDIOBJ);
    RoundRect(hdc, l, t, r, b, 14, 14);
    SelectObject(hdc, old_br);
    SelectObject(hdc, old_pen);
    DeleteObject(pen as HGDIOBJ);
}

unsafe fn draw_button(dis: &DRAWITEMSTRUCT, ui: &UiHandles) {
    let is_primary = dis.CtlID == ID_BTN_PRIMARY as u32;
    let is_disabled = (dis.itemState & 0x0004) != 0; // ODS_DISABLED
    let is_pressed = (dis.itemState & 0x0001) != 0;  // ODS_SELECTED

    let (fill_br, border_clr, txt_clr) = if is_primary {
        if is_disabled {
            (ui.br_track, CLR_CARD_BORDER, CLR_MUTED)
        } else if is_pressed {
            (ui.br_accent, CLR_ACCENT, CLR_BG)
        } else {
            (ui.br_accent, CLR_TEXT, CLR_BG)
        }
    } else if is_pressed {
        (ui.br_accent, CLR_ACCENT, CLR_BG)
    } else {
        (ui.br_btn_sec, CLR_CARD_BORDER, CLR_BTN_SEC_TXT)
    };

    FillRect(dis.hDC, &dis.rcItem, ui.br_bg);
    draw_rounded_card(
        dis.hDC,
        dis.rcItem.left,
        dis.rcItem.top,
        dis.rcItem.right,
        dis.rcItem.bottom,
        fill_br,
        border_clr,
    );

    let label = get_hwnd_text(dis.hwndItem);
    let wlabel = wide(&label);
    let mut rc = dis.rcItem;
    SetBkMode(dis.hDC, TRANSPARENT);
    SetTextColor(dis.hDC, txt_clr);
    let old_font = SelectObject(
        dis.hDC,
        if is_primary { ui.font_bold } else { ui.font_body } as HGDIOBJ,
    );
    DrawTextW(
        dis.hDC,
        wlabel.as_ptr(),
        -1,
        &mut rc,
        DT_CENTER | DT_VCENTER | DT_SINGLELINE | DT_NOPREFIX,
    );
    SelectObject(dis.hDC, old_font);
}

unsafe extern "system" fn wnd_proc(hwnd: HWND, msg: UINT, wparam: WPARAM, lparam: LPARAM) -> LRESULT {
    match msg {
        WM_CREATE => {
            let inst = GetModuleHandleW(std::ptr::null());
            let uninstall = UNINSTALL_MODE.load(Ordering::SeqCst);

            let dark: DWORD = 1;
            let corner: DWORD = DWMWCP_ROUND;
            let cap_clr: DWORD = CLR_BG;
            let brd_clr: DWORD = CLR_CARD_BORDER;
            let _ = DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, &dark as *const _ as *const c_void, 4);
            let _ = DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, &corner as *const _ as *const c_void, 4);
            let _ = DwmSetWindowAttribute(hwnd, DWMWA_CAPTION_COLOR, &cap_clr as *const _ as *const c_void, 4);
            let _ = DwmSetWindowAttribute(hwnd, DWMWA_BORDER_COLOR, &brd_clr as *const _ as *const c_void, 4);

            let font_title = make_font(-24, 700);
            let font_sub = make_font(-14, 400);
            let font_body = make_font(-14, 400);
            let font_bold = make_font(-14, 600);

            let br_bg = CreateSolidBrush(CLR_BG);
            let br_card = CreateSolidBrush(CLR_CARD);
            let br_edit = CreateSolidBrush(CLR_EDIT_BG);
            let br_track = CreateSolidBrush(CLR_TRACK);
            let br_accent = CreateSolidBrush(CLR_ACCENT);
            let br_btn_sec = CreateSolidBrush(CLR_BTN_SEC);
            let br_green = CreateSolidBrush(CLR_GREEN);
            let br_err = CreateSolidBrush(CLR_ERR);

            let mut edit_path = std::ptr::null_mut();
            let mut btn_browse = std::ptr::null_mut();
            let mut chk_startmenu = std::ptr::null_mut();
            let mut chk_desktop = std::ptr::null_mut();
            let mut chk_drift = std::ptr::null_mut();
            let mut chk_launch = std::ptr::null_mut();
            let mut chk_delvault = std::ptr::null_mut();

            let btn_primary;
            let btn_cancel;

            if !uninstall {
                let def_dir = default_install_dir().to_string_lossy().to_string();
                edit_path = create_ctrl(
                    "EDIT",
                    &def_dir,
                    WS_TABSTOP | WS_BORDER | ES_AUTOHSCROLL,
                    0,
                    38,
                    138,
                    398,
                    28,
                    hwnd,
                    ID_EDIT_PATH,
                    inst,
                    font_body,
                );
                btn_browse = create_ctrl(
                    "BUTTON",
                    "Browse...",
                    WS_TABSTOP | BS_OWNERDRAW,
                    0,
                    446,
                    137,
                    96,
                    30,
                    hwnd,
                    ID_BTN_BROWSE,
                    inst,
                    font_body,
                );

                chk_startmenu = create_ctrl(
                    "BUTTON",
                    "Create Start Menu shortcut",
                    WS_TABSTOP | BS_AUTOCHECKBOX,
                    0,
                    38,
                    206,
                    240,
                    24,
                    hwnd,
                    ID_CHK_STARTMENU,
                    inst,
                    font_body,
                );
                SendMessageW(chk_startmenu, BM_SETCHECK, BST_CHECKED, 0);

                chk_desktop = create_ctrl(
                    "BUTTON",
                    "Create Desktop shortcut",
                    WS_TABSTOP | BS_AUTOCHECKBOX,
                    0,
                    304,
                    206,
                    230,
                    24,
                    hwnd,
                    ID_CHK_DESKTOP,
                    inst,
                    font_body,
                );
                SendMessageW(chk_desktop, BM_SETCHECK, BST_CHECKED, 0);

                chk_drift = create_ctrl(
                    "BUTTON",
                    "Enable Weekly Drift Guard task",
                    WS_TABSTOP | BS_AUTOCHECKBOX,
                    0,
                    38,
                    238,
                    255,
                    24,
                    hwnd,
                    ID_CHK_DRIFTGUARD,
                    inst,
                    font_body,
                );
                SendMessageW(chk_drift, BM_SETCHECK, BST_CHECKED, 0);

                chk_launch = create_ctrl(
                    "BUTTON",
                    "Launch Flash Optimizer on Finish",
                    WS_TABSTOP | BS_AUTOCHECKBOX,
                    0,
                    304,
                    238,
                    245,
                    24,
                    hwnd,
                    ID_CHK_LAUNCH,
                    inst,
                    font_body,
                );
                SendMessageW(chk_launch, BM_SETCHECK, BST_CHECKED, 0);

                btn_cancel = create_ctrl(
                    "BUTTON",
                    "Cancel",
                    WS_TABSTOP | BS_OWNERDRAW,
                    0,
                    310,
                    374,
                    108,
                    36,
                    hwnd,
                    ID_BTN_CANCEL,
                    inst,
                    font_body,
                );
                btn_primary = create_ctrl(
                    "BUTTON",
                    "Install Now",
                    WS_TABSTOP | BS_OWNERDRAW,
                    0,
                    430,
                    374,
                    126,
                    36,
                    hwnd,
                    ID_BTN_PRIMARY,
                    inst,
                    font_bold,
                );
                set_progress(hwnd, 0, "Ready to install Flash Optimizer (7 modules + Rust core).", false);
            } else {
                chk_delvault = create_ctrl(
                    "BUTTON",
                    "Also delete saved Backup Vault (%ProgramData%\\FlashOptimizer)",
                    WS_TABSTOP | BS_AUTOCHECKBOX,
                    0,
                    38,
                    136,
                    464,
                    26,
                    hwnd,
                    ID_CHK_DELVAULT,
                    inst,
                    font_body,
                );

                btn_cancel = create_ctrl(
                    "BUTTON",
                    "Cancel",
                    WS_TABSTOP | BS_OWNERDRAW,
                    0,
                    270,
                    254,
                    108,
                    36,
                    hwnd,
                    ID_BTN_CANCEL,
                    inst,
                    font_body,
                );
                btn_primary = create_ctrl(
                    "BUTTON",
                    "Uninstall Now",
                    WS_TABSTOP | BS_OWNERDRAW,
                    0,
                    390,
                    254,
                    126,
                    36,
                    hwnd,
                    ID_BTN_PRIMARY,
                    inst,
                    font_bold,
                );
                set_progress(hwnd, 0, "Ready to remove Flash Optimizer.", false);
            }

            let _ = UI.set(SendUi(UiHandles {
                hwnd,
                edit_path,
                btn_browse,
                chk_startmenu,
                chk_desktop,
                chk_drift,
                chk_launch,
                chk_delvault,
                btn_primary,
                btn_cancel,
                font_title,
                font_sub,
                font_body,
                font_bold,
                br_bg,
                br_card,
                br_edit,
                br_track,
                br_accent,
                br_btn_sec,
                br_green,
                br_err,
            }));
            0
        }
        WM_CTLCOLORSTATIC | WM_CTLCOLORBTN => {
            if let Some(ui) = get_ui() {
                let hdc = wparam as HDC;
                SetTextColor(hdc, CLR_TEXT);
                SetBkColor(hdc, CLR_CARD);
                SetBkMode(hdc, OPAQUE);
                return ui.br_card as LRESULT;
            }
            DefWindowProcW(hwnd, msg, wparam, lparam)
        }
        WM_CTLCOLOREDIT => {
            if let Some(ui) = get_ui() {
                let hdc = wparam as HDC;
                SetTextColor(hdc, CLR_TEXT);
                SetBkColor(hdc, CLR_EDIT_BG);
                return ui.br_edit as LRESULT;
            }
            DefWindowProcW(hwnd, msg, wparam, lparam)
        }
        WM_DRAWITEM => {
            if let Some(ui) = get_ui() {
                let dis = &*(lparam as *const DRAWITEMSTRUCT);
                draw_button(dis, ui);
                return 1;
            }
            0
        }
        WM_PAINT => {
            let mut ps: PAINTSTRUCT = zeroed();
            let hdc = BeginPaint(hwnd, &mut ps);
            if let Some(ui) = get_ui() {
                let mut client: RECT = zeroed();
                GetClientRect(hwnd, &mut client);
                FillRect(hdc, &client, ui.br_bg);
                SetBkMode(hdc, TRANSPARENT);

                let uninstall = UNINSTALL_MODE.load(Ordering::SeqCst);

                // Top header title & tagline
                let old_f = SelectObject(hdc, ui.font_title as HGDIOBJ);
                SetTextColor(hdc, CLR_TEXT);
                let mut rc_title = RECT { left: 26, top: 18, right: client.right - 26, bottom: 52 };
                let title_w = wide(if uninstall { "Uninstall Flash Optimizer" } else { "Flash Optimizer" });
                DrawTextW(hdc, title_w.as_ptr(), -1, &mut rc_title, DT_LEFT | DT_SINGLELINE);

                SelectObject(hdc, ui.font_sub as HGDIOBJ);
                SetTextColor(hdc, CLR_ACCENT);
                let mut rc_sub = RECT { left: 26, top: 52, right: client.right - 26, bottom: 76 };
                let sub_w = wide(if uninstall {
                    "Remove binaries, shortcuts, and scheduled tasks cleanly"
                } else {
                    "Zero Bloat. Pure Speed.  |  Interactive Liquid Glass Setup"
                });
                DrawTextW(hdc, sub_w.as_ptr(), -1, &mut rc_sub, DT_LEFT | DT_SINGLELINE);

                if !uninstall {
                    // Card 1: Destination
                    draw_rounded_card(hdc, 24, 92, client.right - 24, 182, ui.br_card, CLR_CARD_BORDER);
                    SelectObject(hdc, ui.font_bold as HGDIOBJ);
                    SetTextColor(hdc, CLR_MUTED);
                    let mut rc_l1 = RECT { left: 38, top: 106, right: client.right - 38, bottom: 130 };
                    let l1 = wide("DESTINATION FOLDER");
                    DrawTextW(hdc, l1.as_ptr(), -1, &mut rc_l1, DT_LEFT | DT_SINGLELINE);

                    // Card 2: Options
                    draw_rounded_card(hdc, 24, 194, client.right - 24, 276, ui.br_card, CLR_CARD_BORDER);

                    // Progress region
                    let prog_top = 294;
                    let (pct, status, is_err) = PROGRESS_STATE
                        .lock()
                        .ok()
                        .and_then(|g| g.clone())
                        .map(|s| (s.percent, s.status, s.is_error))
                        .unwrap_or((0, String::new(), false));

                    SelectObject(hdc, ui.font_body as HGDIOBJ);
                    SetTextColor(hdc, if is_err { CLR_ERR } else { CLR_TEXT });
                    let mut rc_st = RECT { left: 26, top: prog_top, right: client.right - 80, bottom: prog_top + 22 };
                    let st_w = wide(&status);
                    DrawTextW(hdc, st_w.as_ptr(), -1, &mut rc_st, DT_LEFT | DT_SINGLELINE | DT_END_ELLIPSIS | DT_NOPREFIX);

                    SetTextColor(hdc, CLR_ACCENT);
                    let mut rc_pct = RECT { left: client.right - 76, top: prog_top, right: client.right - 26, bottom: prog_top + 22 };
                    let pct_w = wide(&format!("{pct}%"));
                    DrawTextW(hdc, pct_w.as_ptr(), -1, &mut rc_pct, DT_CENTER | DT_SINGLELINE);

                    let bar_l = 26;
                    let bar_r = client.right - 26;
                    let bar_t = prog_top + 28;
                    let bar_b = bar_t + 16;
                    draw_rounded_card(hdc, bar_l, bar_t, bar_r, bar_b, ui.br_track, CLR_CARD_BORDER);

                    if pct > 0 {
                        let fill_w = ((bar_r - bar_l - 4) * pct) / 100;
                        let fill_br = if is_err {
                            ui.br_err
                        } else if pct >= 100 {
                            ui.br_green
                        } else {
                            ui.br_accent
                        };
                        draw_rounded_card(
                            hdc,
                            bar_l + 2,
                            bar_t + 2,
                            (bar_l + 2 + fill_w).max(bar_l + 10).min(bar_r - 2),
                            bar_b - 2,
                            fill_br,
                            CLR_ACCENT_DARK,
                        );
                    }
                } else {
                    draw_rounded_card(hdc, 24, 92, client.right - 24, 178, ui.br_card, CLR_CARD_BORDER);
                    SelectObject(hdc, ui.font_bold as HGDIOBJ);
                    SetTextColor(hdc, CLR_MUTED);
                    let mut rc_l1 = RECT { left: 38, top: 106, right: client.right - 38, bottom: 130 };
                    let l1 = wide("UNINSTALL OPTIONS");
                    DrawTextW(hdc, l1.as_ptr(), -1, &mut rc_l1, DT_LEFT | DT_SINGLELINE);

                    let prog_top = 194;
                    let (pct, status, is_err) = PROGRESS_STATE
                        .lock()
                        .ok()
                        .and_then(|g| g.clone())
                        .map(|s| (s.percent, s.status, s.is_error))
                        .unwrap_or((0, String::new(), false));

                    SelectObject(hdc, ui.font_body as HGDIOBJ);
                    SetTextColor(hdc, if is_err { CLR_ERR } else { CLR_TEXT });
                    let mut rc_st = RECT { left: 26, top: prog_top, right: client.right - 80, bottom: prog_top + 22 };
                    let st_w = wide(&status);
                    DrawTextW(hdc, st_w.as_ptr(), -1, &mut rc_st, DT_LEFT | DT_SINGLELINE | DT_END_ELLIPSIS | DT_NOPREFIX);

                    let bar_l = 26;
                    let bar_r = client.right - 26;
                    let bar_t = prog_top + 26;
                    let bar_b = bar_t + 14;
                    draw_rounded_card(hdc, bar_l, bar_t, bar_r, bar_b, ui.br_track, CLR_CARD_BORDER);
                    if pct > 0 {
                        let fill_w = ((bar_r - bar_l - 4) * pct) / 100;
                        let fill_br = if is_err { ui.br_err } else if pct >= 100 { ui.br_green } else { ui.br_accent };
                        draw_rounded_card(
                            hdc,
                            bar_l + 2,
                            bar_t + 2,
                            (bar_l + 2 + fill_w).max(bar_l + 10).min(bar_r - 2),
                            bar_b - 2,
                            fill_br,
                            CLR_ACCENT_DARK,
                        );
                    }
                }

                SelectObject(hdc, old_f);
            }
            EndPaint(hwnd, &ps);
            0
        }
        WM_COMMAND => {
            let id = (wparam & 0xFFFF) as i32;
            let uninstall = UNINSTALL_MODE.load(Ordering::SeqCst);
            if id == ID_BTN_BROWSE && !uninstall && !IS_WORKING.load(Ordering::SeqCst) {
                if let Some(ui) = get_ui() {
                    let cur = get_hwnd_text(ui.edit_path);
                    if let Some(picked) = browse_folder(hwnd, &cur) {
                        let w = wide(&picked.to_string_lossy());
                        SetWindowTextW(ui.edit_path, w.as_ptr());
                    }
                }
            } else if id == ID_BTN_CANCEL {
                if !IS_WORKING.load(Ordering::SeqCst) {
                    DestroyWindow(hwnd);
                }
            } else if id == ID_BTN_PRIMARY {
                if IS_WORKING.load(Ordering::SeqCst) {
                    return 0;
                }
                if IS_FINISHED.load(Ordering::SeqCst) {
                    if !uninstall && !HAS_ERROR.load(Ordering::SeqCst) {
                        if let Some(ui) = get_ui() {
                            if is_checked(ui.chk_launch) {
                                if let Ok(guard) = INSTALLED_EXE.lock() {
                                    if let Some(exe) = guard.as_ref() {
                                        launch_exe(exe);
                                    }
                                }
                            }
                        }
                    }
                    DestroyWindow(hwnd);
                    return 0;
                }

                IS_WORKING.store(true, Ordering::SeqCst);
                HAS_ERROR.store(false, Ordering::SeqCst);
                if let Some(ui) = get_ui() {
                    EnableWindow(ui.btn_primary, 0);
                    EnableWindow(ui.btn_cancel, 0);
                    if !uninstall {
                        EnableWindow(ui.edit_path, 0);
                        EnableWindow(ui.btn_browse, 0);
                        EnableWindow(ui.chk_startmenu, 0);
                        EnableWindow(ui.chk_desktop, 0);
                        EnableWindow(ui.chk_drift, 0);

                        let dir_text = get_hwnd_text(ui.edit_path);
                        let target_dir = if dir_text.trim().is_empty() {
                            default_install_dir()
                        } else {
                            PathBuf::from(dir_text.trim())
                        };
                        let opts = InstallOptions {
                            target_dir,
                            create_startmenu: is_checked(ui.chk_startmenu),
                            create_desktop: is_checked(ui.chk_desktop),
                            enable_drift_guard: is_checked(ui.chk_drift),
                        };
                        let hwnd_num = hwnd as usize;
                        thread::spawn(move || {
                            let h = hwnd_num as HWND;
                            match perform_install(&opts, h) {
                                Ok(exe) => {
                                    if let Ok(mut guard) = INSTALLED_EXE.lock() {
                                        *guard = Some(exe);
                                    }
                                    PostMessageW(h, WM_APP_DONE, 1, 0);
                                }
                                Err(e) => {
                                    set_progress(h, 0, &format!("Error: {e}"), true);
                                    PostMessageW(h, WM_APP_DONE, 0, 0);
                                }
                            }
                        });
                    } else {
                        EnableWindow(ui.chk_delvault, 0);
                        let del_vault = is_checked(ui.chk_delvault);
                        let hwnd_num = hwnd as usize;
                        thread::spawn(move || {
                            let h = hwnd_num as HWND;
                            match perform_uninstall(del_vault, h) {
                                Ok(()) => {
                                    PostMessageW(h, WM_APP_DONE, 1, 0);
                                }
                                Err(e) => {
                                    set_progress(h, 0, &format!("Uninstall error: {e}"), true);
                                    PostMessageW(h, WM_APP_DONE, 0, 0);
                                }
                            }
                        });
                    }
                }
            }
            0
        }
        WM_APP_PROGRESS => {
            InvalidateRect(hwnd, std::ptr::null(), 0);
            0
        }
        WM_APP_DONE => {
            IS_WORKING.store(false, Ordering::SeqCst);
            IS_FINISHED.store(true, Ordering::SeqCst);
            let ok = wparam != 0;
            HAS_ERROR.store(!ok, Ordering::SeqCst);
            if let Some(ui) = get_ui() {
                EnableWindow(ui.btn_primary, 1);
                EnableWindow(ui.btn_cancel, 1);
                let uninstall = UNINSTALL_MODE.load(Ordering::SeqCst);
                let txt = if !ok {
                    "Close"
                } else if !uninstall && is_checked(ui.chk_launch) {
                    "Launch & Finish"
                } else {
                    "Finish"
                };
                let wt = wide(txt);
                SetWindowTextW(ui.btn_primary, wt.as_ptr());
                let wc = wide("Close");
                SetWindowTextW(ui.btn_cancel, wc.as_ptr());
            }
            InvalidateRect(hwnd, std::ptr::null(), 0);
            0
        }
        WM_CLOSE => {
            if !IS_WORKING.load(Ordering::SeqCst) {
                DestroyWindow(hwnd);
            }
            0
        }
        WM_DESTROY => {
            PostQuitMessage(0);
            0
        }
        _ => DefWindowProcW(hwnd, msg, wparam, lparam),
    }
}

fn run_gui(uninstall: bool) -> i32 {
    UNINSTALL_MODE.store(uninstall, Ordering::SeqCst);
    unsafe {
        let inst = GetModuleHandleW(std::ptr::null());
        let cls_name = wide("FlashOptimizerSetupWizard");
        let wnd_title = wide(if uninstall {
            "Uninstall Flash Optimizer"
        } else {
            "Flash Optimizer Setup"
        });

        let wcx = WNDCLASSEXW {
            cbSize: size_of::<WNDCLASSEXW>() as UINT,
            style: CS_HREDRAW | CS_VREDRAW,
            lpfnWndProc: Some(wnd_proc),
            cbClsExtra: 0,
            cbWndExtra: 0,
            hInstance: inst,
            hIcon: std::ptr::null_mut(),
            hCursor: LoadCursorW(std::ptr::null_mut(), IDC_ARROW),
            hbrBackground: CreateSolidBrush(CLR_BG),
            lpszMenuName: std::ptr::null(),
            lpszClassName: cls_name.as_ptr(),
            hIconSm: std::ptr::null_mut(),
        };
        RegisterClassExW(&wcx);

        let w = if uninstall { 544 } else { 584 };
        let h = if uninstall { 340 } else { 460 };
        let sx = GetSystemMetrics(SM_CXSCREEN);
        let sy = GetSystemMetrics(SM_CYSCREEN);
        let x = ((sx - w) / 2).max(20);
        let y = ((sy - h) / 2).max(20);

        let hwnd = CreateWindowExW(
            0,
            cls_name.as_ptr(),
            wnd_title.as_ptr(),
            WS_OVERLAPPED | WS_CAPTION | WS_SYSMENU | WS_MINIMIZEBOX,
            x,
            y,
            w,
            h,
            std::ptr::null_mut(),
            std::ptr::null_mut(),
            inst,
            std::ptr::null(),
        );
        if hwnd.is_null() {
            return 1;
        }

        ShowWindow(hwnd, SW_SHOW);
        UpdateWindow(hwnd);

        let mut msg: MSG = zeroed();
        while GetMessageW(&mut msg, std::ptr::null_mut(), 0, 0) > 0 {
            if IsDialogMessageW(hwnd, &msg) == 0 {
                TranslateMessage(&msg);
                DispatchMessageW(&msg);
            }
        }
        0
    }
}

fn silent_install() -> i32 {
    let opts = InstallOptions {
        target_dir: default_install_dir(),
        create_startmenu: true,
        create_desktop: true,
        enable_drift_guard: false,
    };
    match perform_install(&opts, std::ptr::null_mut()) {
        Ok(_) => 0,
        Err(e) => {
            msgbox(&format!("Silent installation failed: {e}"), "Flash Optimizer Setup", MB_OK | MB_ICONERROR);
            1
        }
    }
}

fn silent_uninstall() -> i32 {
    match perform_uninstall(false, std::ptr::null_mut()) {
        Ok(()) => 0,
        Err(e) => {
            msgbox(&format!("Uninstall failed: {e}"), "Flash Optimizer Uninstall", MB_OK | MB_ICONERROR);
            1
        }
    }
}

fn main() {
    let args: Vec<String> = env::args().skip(1).collect();
    let is_uninstall = args.iter().any(|a| a.eq_ignore_ascii_case("--uninstall"));
    let is_silent = args
        .iter()
        .any(|a| a.eq_ignore_ascii_case("--silent") || a.eq_ignore_ascii_case("/S"));

    let code = match (is_uninstall, is_silent) {
        (true, true) => silent_uninstall(),
        (true, false) => run_gui(true),
        (false, true) => silent_install(),
        (false, false) => run_gui(false),
    };
    std::process::exit(code);
}
