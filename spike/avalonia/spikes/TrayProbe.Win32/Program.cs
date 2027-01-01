// S2 tray spike: a bare Win32 Shell_NotifyIcon fallback hosted by an
// Avalonia 12.2.2 process (no WinForms reference).
//
// It creates a hidden Win32 window on the Avalonia UI thread, registers a
// notification-area icon with a callback message, and then posts that callback
// message to its own window to prove the window procedure runs under
// Avalonia's message pump and that the right-button branch can read
// GetCursorPos. This is NOT a real tray click: no input is synthesised at the
// OS level. A real right/left click on the tray icon still needs a manual check.
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;

namespace TrayProbe.Win32;

internal sealed class ProbeApp : Application
{
}

internal static class Program
{
    private const uint WM_APP = 0x8000;
    private const uint WM_TRAY_CALLBACK = WM_APP + 1;
    private const uint WM_LBUTTONUP = 0x0202;
    private const uint WM_RBUTTONUP = 0x0205;
    private const uint WM_CONTEXTMENU = 0x007B;

    private const uint NIM_ADD = 0x00000000;
    private const uint NIM_DELETE = 0x00000002;
    private const uint NIF_MESSAGE = 0x00000001;
    private const uint NIF_ICON = 0x00000002;
    private const uint NIF_TIP = 0x00000004;
    private const uint IMAGE_ICON = 1;
    private const uint LR_LOADFROMFILE = 0x0010;
    private const uint LR_DEFAULTSIZE = 0x0040;

    private static readonly List<string> Log = new();
    private static readonly WndProcProc WndProcDelegate = WndProc;
    private static IntPtr _hwnd;
    private static IntPtr _iconHandle;
    private static uint _taskbarCreatedMessage;
    private static NOTIFYICONDATAW _nid;
    private static bool _iconAdded;

    private delegate IntPtr WndProcProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NOTIFYICONDATAW
    {
        public uint cbSize;
        public IntPtr hWnd;
        public uint uID;
        public uint uFlags;
        public uint uCallbackMessage;
        public IntPtr hIcon;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string szTip;

        public uint dwState;
        public uint dwStateMask;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        public string szInfo;

        public uint uVersion;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        public string szInfoTitle;

        public uint dwInfoFlags;
        public Guid guidItem;
        public IntPtr hBalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WNDCLASSEXW
    {
        public uint cbSize;
        public uint style;
        public WndProcProc lpfnWndProc;
        public int cbClsExtra;
        public int cbWndExtra;
        public IntPtr hInstance;
        public IntPtr hIcon;
        public IntPtr hCursor;
        public IntPtr hbrBackground;
        public string? lpszMenuName;
        public string lpszClassName;
        public IntPtr hIconSm;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X;
        public int Y;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern ushort RegisterClassExW(ref WNDCLASSEXW lpwcx);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr CreateWindowExW(
        uint dwExStyle,
        string lpClassName,
        string lpWindowName,
        uint dwStyle,
        int x,
        int y,
        int nWidth,
        int nHeight,
        IntPtr hWndParent,
        IntPtr hMenu,
        IntPtr hInstance,
        IntPtr lpParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyWindow(IntPtr hWnd);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr DefWindowProcW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern uint RegisterWindowMessageW(string lpString);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool PostMessageW(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool GetCursorPos(out POINT lpPoint);

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr LoadImageW(IntPtr hInst, string name, uint type, int cx, int cy, uint fuLoad);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool DestroyIcon(IntPtr hIcon);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr GetModuleHandleW(string? lpModuleName);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern bool Shell_NotifyIconW(uint dwMessage, ref NOTIFYICONDATAW lpData);

    [STAThread]
    public static int Main(string[] args)
    {
        string? iconPath = null;
        string? logPath = null;
        var holdMs = 3000;
        for (var i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--icon" when i + 1 < args.Length:
                    iconPath = args[++i];
                    break;
                case "--log" when i + 1 < args.Length:
                    logPath = args[++i];
                    break;
                case "--hold-ms" when i + 1 < args.Length:
                    holdMs = int.Parse(args[++i]);
                    break;
            }
        }

        var exitCode = 1;
        try
        {
            iconPath ??= Path.Combine(AppContext.BaseDirectory, "Assets", "icon.ico");

            var lifetime = new ClassicDesktopStyleApplicationLifetime
            {
                ShutdownMode = ShutdownMode.OnExplicitShutdown,
            };
            AppBuilder.Configure<ProbeApp>()
                .UsePlatformDetect()
                .LogToTrace()
                .SetupWithLifetime(lifetime);
            Log.Add($"Avalonia initialized; runtime={Environment.Version}; process arch={RuntimeInformation.ProcessArchitecture}");

            // 1. Hidden Win32 window on the Avalonia UI thread.
            var hInstance = GetModuleHandleW(null);
            var className = "QuotaTrayS2TrayProbe_" + Environment.ProcessId;
            var wc = new WNDCLASSEXW
            {
                cbSize = (uint)Marshal.SizeOf<WNDCLASSEXW>(),
                lpfnWndProc = WndProcDelegate,
                hInstance = hInstance,
                lpszClassName = className,
            };
            var atom = RegisterClassExW(ref wc);
            if (atom == 0)
            {
                throw new InvalidOperationException("RegisterClassExW failed: " + Marshal.GetLastWin32Error());
            }

            _hwnd = CreateWindowExW(0, className, "QuotaTrayS2TrayProbe", 0, 0, 0, 0, 0, IntPtr.Zero, IntPtr.Zero, hInstance, IntPtr.Zero);
            if (_hwnd == IntPtr.Zero)
            {
                throw new InvalidOperationException("CreateWindowExW failed: " + Marshal.GetLastWin32Error());
            }

            _taskbarCreatedMessage = RegisterWindowMessageW("TaskbarCreated");
            Log.Add($"Hidden window created: hwnd=0x{_hwnd.ToInt64():X}; TaskbarCreated=0x{_taskbarCreatedMessage:X}");

            // 2. Register the notification-area icon.
            _iconHandle = LoadImageW(IntPtr.Zero, iconPath, IMAGE_ICON, 0, 0, LR_LOADFROMFILE | LR_DEFAULTSIZE);
            Log.Add($"LoadImageW({Path.GetFileName(iconPath)}) -> hIcon=0x{_iconHandle.ToInt64():X} (err={Marshal.GetLastWin32Error()})");
            _nid = new NOTIFYICONDATAW
            {
                cbSize = (uint)Marshal.SizeOf<NOTIFYICONDATAW>(),
                hWnd = _hwnd,
                uID = 1,
                uFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP,
                uCallbackMessage = WM_TRAY_CALLBACK,
                hIcon = _iconHandle,
                szTip = "Quota Tray S2 spike (auto-removes)",
                szInfo = string.Empty,
                szInfoTitle = string.Empty,
            };
            _iconAdded = Shell_NotifyIconW(NIM_ADD, ref _nid);
            Log.Add($"Shell_NotifyIconW(NIM_ADD) -> {_iconAdded} (err={Marshal.GetLastWin32Error()}); cbSize={_nid.cbSize}; callbackMessage=0x{WM_TRAY_CALLBACK:X}; tip='{_nid.szTip}'");

            // 3. Synthetic self-posted callback (NOT an OS-level click).
            var postTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            postTimer.Tick += (_, _) =>
            {
                postTimer.Stop();
                var posted = PostMessageW(_hwnd, WM_TRAY_CALLBACK, (IntPtr)1, (IntPtr)WM_RBUTTONUP);
                Log.Add($"Posted synthetic WM_TRAY_CALLBACK with lParam=0x{WM_RBUTTONUP:X} (WM_RBUTTONUP) -> {posted}; this is a self-post, not a real tray click");
            };
            postTimer.Start();

            // 4. Remove the icon, then close the hidden window.
            var removeTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Math.Max(holdMs, 1200)) };
            removeTimer.Tick += (_, _) =>
            {
                removeTimer.Stop();
                _nid.uFlags = 0;
                var removed = Shell_NotifyIconW(NIM_DELETE, ref _nid);
                Log.Add($"Shell_NotifyIconW(NIM_DELETE) -> {removed} (err={Marshal.GetLastWin32Error()})");
                _iconAdded = false;
                if (_iconHandle != IntPtr.Zero)
                {
                    DestroyIcon(_iconHandle);
                    _iconHandle = IntPtr.Zero;
                }

                DestroyWindow(_hwnd);
                _hwnd = IntPtr.Zero;
                Log.Add("Hidden window destroyed; icon and HICON cleaned up");
                lifetime.Shutdown();
            };
            removeTimer.Start();

            lifetime.Start(args);
            Log.Add("Avalonia dispatcher loop exited cleanly");
            exitCode = 0;
        }
        catch (Exception ex)
        {
            Log.Add("EXCEPTION: " + ex);
            if (_iconAdded)
            {
                _nid.uFlags = 0;
                Shell_NotifyIconW(NIM_DELETE, ref _nid);
            }

            exitCode = 1;
        }
        finally
        {
            WriteLog(logPath, exitCode);
        }

        return exitCode;
    }

    private static IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        if (msg == WM_TRAY_CALLBACK)
        {
            var evt = (uint)(lParam.ToInt64() & 0xFFFF);
            var name = evt switch
            {
                WM_LBUTTONUP => "WM_LBUTTONUP",
                WM_RBUTTONUP => "WM_RBUTTONUP",
                WM_CONTEXTMENU => "WM_CONTEXTMENU",
                _ => $"0x{evt:X}",
            };
            var ok = GetCursorPos(out var pt);
            Log.Add($"[callback] WM_TRAY_CALLBACK received: id={wParam}; event={name}; GetCursorPos -> ({pt.X},{pt.Y}) ok={ok}");
            return IntPtr.Zero;
        }

        if (_taskbarCreatedMessage != 0 && msg == _taskbarCreatedMessage)
        {
            Log.Add("[callback] TaskbarCreated received; re-adding icon");
            if (!_iconAdded)
            {
                _iconAdded = Shell_NotifyIconW(NIM_ADD, ref _nid);
            }

            return IntPtr.Zero;
        }

        return DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private static void WriteLog(string? logPath, int exitCode)
    {
        Log.Add($"exit={exitCode}");
        var lines = Log.ToArray();
        foreach (var line in lines)
        {
            Console.WriteLine(line);
        }

        if (logPath is not null)
        {
            File.WriteAllLines(logPath, lines);
        }
    }
}
