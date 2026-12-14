using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using FluidOpt.Core;

namespace FluidOpt.App;

public sealed partial class TrayIconService : IDisposable
{
    private const int WmTrayCallback = 0x8000 + 42;
    private const int WmLButtonUp = 0x0202;
    private const int WmLButtonDblClk = 0x0203;
    private const int WmRButtonUp = 0x0205;

    private const uint NimAdd = 0x00000000;
    private const uint NimModify = 0x00000001;
    private const uint NimDelete = 0x00000002;

    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;
    private const uint NifInfo = 0x00000010;
    private const uint NiifInfo = 0x00000001;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        public int cbSize;
        public nint hWnd;
        public int uID;
        public uint uFlags;
        public int uCallbackMessage;
        public nint hIcon;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;
        public int dwState;
        public int dwStateMask;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;
        public int uTimeoutOrVersion;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;
        public uint dwInfoFlags;
        public Guid guidItem;
        public nint hBalloonIcon;
    }

    [DllImport("shell32.dll", EntryPoint = "Shell_NotifyIconW", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(uint dwMessage, ref NotifyIconData lpData);

    [LibraryImport("shell32.dll", EntryPoint = "ExtractIconExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial uint ExtractIconEx(string lpszFile, int nIconIndex, out nint phiconLarge, out nint phiconSmall, uint nIcons);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool DestroyIcon(nint hIcon);

    [LibraryImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetForegroundWindow(nint hWnd);

    private readonly Window _window;
    private readonly Action _onShowWindow;
    private readonly Action _onQuickTrimRam;
    private readonly Action _onToggleFocusBoost;
    private readonly Action _onExitApp;
    private readonly ContextMenu _trayMenu;
    private HwndSource? _hwndSource;
    private nint _hIcon;
    private bool _added;
    private bool _disposed;

    public TrayIconService(
        Window window,
        Action onShowWindow,
        Action onQuickTrimRam,
        Action onToggleFocusBoost,
        Action onExitApp)
    {
        _window = window;
        _onShowWindow = onShowWindow;
        _onQuickTrimRam = onQuickTrimRam;
        _onToggleFocusBoost = onToggleFocusBoost;
        _onExitApp = onExitApp;

        _trayMenu = BuildContextMenu();
    }

    public void Initialize()
    {
        if (_added) return;

        var helper = new WindowInteropHelper(_window);
        if (helper.Handle == nint.Zero) return;

        _hwndSource = HwndSource.FromHwnd(helper.Handle);
        _hwndSource?.AddHook(WndProc);

        var exePath = Environment.ProcessPath ?? "";
        if (!string.IsNullOrEmpty(exePath))
        {
            ExtractIconEx(exePath, 0, out var hLarge, out var hSmall, 1);
            if (hSmall != nint.Zero)
            {
                _hIcon = hSmall;
                if (hLarge != nint.Zero) DestroyIcon(hLarge);
            }
            else
            {
                _hIcon = hLarge;
            }
        }

        var data = CreateData(NifMessage | NifIcon | NifTip, "Flash Optimizer — Running");
        _added = Shell_NotifyIcon(NimAdd, ref data);
    }

    public void UpdateTooltip(string tip)
    {
        if (!_added || _disposed) return;
        var data = CreateData(NifTip, tip.Length > 120 ? tip[..120] : tip);
        Shell_NotifyIcon(NimModify, ref data);
    }

    public void ShowBalloon(string title, string message)
    {
        if (!_added || _disposed) return;
        var data = CreateData(NifInfo, "Flash Optimizer");
        data.szInfoTitle = title.Length > 60 ? title[..60] : title;
        data.szInfo = message.Length > 250 ? message[..250] : message;
        data.dwInfoFlags = NiifInfo;
        Shell_NotifyIcon(NimModify, ref data);
    }

    private NotifyIconData CreateData(uint flags, string tip)
    {
        var hwnd = _hwndSource?.Handle ?? nint.Zero;
        return new NotifyIconData
        {
            cbSize = Marshal.SizeOf<NotifyIconData>(),
            hWnd = hwnd,
            uID = 1001,
            uFlags = flags,
            uCallbackMessage = WmTrayCallback,
            hIcon = _hIcon,
            szTip = tip,
            szInfo = "",
            szInfoTitle = ""
        };
    }

    private ContextMenu BuildContextMenu()
    {
        var menu = new ContextMenu();
        var openItem = new MenuItem { Header = "Open Flash Optimizer", FontWeight = FontWeights.SemiBold };
        openItem.Click += (_, _) => _onShowWindow();

        var boostItem = new MenuItem { Header = "Toggle Focus Boost" };
        boostItem.Click += (_, _) => _onToggleFocusBoost();

        var trimItem = new MenuItem { Header = "Quick Trim RAM & Standby" };
        trimItem.Click += (_, _) => _onQuickTrimRam();

        var exitItem = new MenuItem { Header = "Exit Flash Optimizer" };
        exitItem.Click += (_, _) => _onExitApp();

        menu.Items.Add(openItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(boostItem);
        menu.Items.Add(trimItem);
        menu.Items.Add(new Separator());
        menu.Items.Add(exitItem);
        return menu;
    }

    private nint WndProc(nint hwnd, int msg, nint wParam, nint lParam, ref bool handled)
    {
        if (msg == WmTrayCallback)
        {
            int mouseMsg = (int)(lParam.ToInt64() & 0xFFFF);
            if (mouseMsg is WmLButtonDblClk or WmLButtonUp)
            {
                _onShowWindow();
                handled = true;
            }
            else if (mouseMsg == WmRButtonUp)
            {
                SetForegroundWindow(hwnd);
                _trayMenu.IsOpen = true;
                handled = true;
            }
        }
        return nint.Zero;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        if (_added)
        {
            var data = CreateData(0, "");
            Shell_NotifyIcon(NimDelete, ref data);
            _added = false;
        }
        _hwndSource?.RemoveHook(WndProc);
        if (_hIcon != nint.Zero)
        {
            DestroyIcon(_hIcon);
            _hIcon = nint.Zero;
        }
    }
}
