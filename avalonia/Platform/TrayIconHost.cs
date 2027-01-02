using System;
using System.IO;
using System.Runtime.InteropServices;
using Avalonia.Threading;

namespace QuotaTray.Avalonia.Platform;

/// <summary>
/// The tray icon for the experiment, built directly on Shell_NotifyIconW with a
/// hidden Win32 window. Avalonia 12.2.2's built-in TrayIcon exposes no button or
/// cursor coordinates (S2 spike), so right-clicks could not open our own 188px
/// menu. The hidden window runs on the Avalonia UI thread; its WndProc posts
/// work back to the dispatcher so no UI is touched inside the native callback.
/// </summary>
public sealed class TrayIconHost : IDisposable
{
    private const string WindowClass = "QuotaTrayAvaloniaTrayHost";
    private const string WindowTitle = "QuotaTrayAvaloniaTrayHost";
    private const uint IconId = 1;
    private const int MaxTooltipChars = 127;

    private static TrayIconHost? _current;
    private static NativeMethods.WndProc? _wndProc;

    private readonly string _iconPath;
    private IntPtr _hwnd;
    private IntPtr _hIcon;
    private bool _ownsIcon;
    private bool _iconAdded;
    private string _tooltip;
    private uint _taskbarCreated;
    private bool _disposed;

    public event Action? LeftClicked;
    public event Action<NativeMethods.Point>? RightClicked;

    public IntPtr Handle => _hwnd;
    public bool IsIconAdded => _iconAdded;
    public string Tooltip => _tooltip;

    public TrayIconHost(string iconPath, string tooltip)
    {
        _iconPath = iconPath;
        _tooltip = Truncate(tooltip);
        _current = this;
        CreateHiddenWindow();
        _hIcon = LoadTrayIcon();
        TryAddIcon();
    }

    private void CreateHiddenWindow()
    {
        var hInstance = NativeMethods.GetModuleHandleW(null);
        if (_wndProc is null)
        {
            _wndProc = StaticWndProc;
            var wc = new NativeMethods.WndClassEx
            {
                CbSize = (uint)Marshal.SizeOf<NativeMethods.WndClassEx>(),
                LpfnWndProc = _wndProc,
                HInstance = hInstance,
                LpszClassName = WindowClass,
            };
            NativeMethods.RegisterClassExW(ref wc);
        }

        _hwnd = NativeMethods.CreateWindowExW(
            0,
            WindowClass,
            WindowTitle,
            0,
            0,
            0,
            0,
            0,
            IntPtr.Zero,
            IntPtr.Zero,
            hInstance,
            IntPtr.Zero);
        if (_hwnd == IntPtr.Zero)
        {
            throw new InvalidOperationException("Could not create the tray message window.");
        }

        _taskbarCreated = NativeMethods.RegisterWindowMessageW("TaskbarCreated");
    }

    private IntPtr LoadTrayIcon()
    {
        var cx = NativeMethods.GetSystemMetrics(NativeMethods.SmCxSmallIcon);
        var cy = NativeMethods.GetSystemMetrics(NativeMethods.SmCySmallIcon);
        if (File.Exists(_iconPath))
        {
            // icon.ico is the generated SHIPPED_BARS mark at eight sizes; asking
            // for the small-icon metric lets Windows pick the crisp cut at 225%.
            var handle = NativeMethods.LoadImageW(
                IntPtr.Zero,
                _iconPath,
                NativeMethods.ImageIcon,
                cx > 0 ? cx : 0,
                cy > 0 ? cy : 0,
                NativeMethods.LrLoadFromFile);
            if (handle != IntPtr.Zero)
            {
                _ownsIcon = true;
                return handle;
            }
        }

        _ownsIcon = false;
        return NativeMethods.LoadIconW(IntPtr.Zero, (IntPtr)NativeMethods.IdiApplication);
    }

    /// <summary>Add the icon (initial attempt and after an Explorer restart).</summary>
    public bool TryAddIcon()
    {
        if (_disposed || _hwnd == IntPtr.Zero || _hIcon == IntPtr.Zero)
        {
            return false;
        }

        var data = BuildData();
        data.UFlags = NativeMethods.NifMessage | NativeMethods.NifIcon | NativeMethods.NifTip;
        _iconAdded = NativeMethods.Shell_NotifyIconW(NativeMethods.NimAdd, ref data);
        return _iconAdded;
    }

    public void UpdateTooltip(string tooltip)
    {
        var next = Truncate(tooltip);
        if (string.Equals(next, _tooltip, StringComparison.Ordinal))
        {
            return;
        }

        _tooltip = next;
        if (_disposed || _hwnd == IntPtr.Zero)
        {
            return;
        }

        if (!_iconAdded)
        {
            TryAddIcon();
            return;
        }

        var data = BuildData();
        data.UFlags = NativeMethods.NifTip;
        var ok = NativeMethods.Shell_NotifyIconW(NativeMethods.NimModify, ref data);
        DebugLog.Write($"Tray tooltip modify ok={ok} text={_tooltip.Replace('\n', '|')}");
    }

    private NativeMethods.NotifyIconData BuildData()
    {
        return new NativeMethods.NotifyIconData
        {
            CbSize = (uint)Marshal.SizeOf<NativeMethods.NotifyIconData>(),
            HWnd = _hwnd,
            UID = IconId,
            UCallbackMessage = NativeMethods.TrayCallbackMessage,
            HIcon = _hIcon,
            SzTip = _tooltip,
            SzInfo = string.Empty,
            SzInfoTitle = string.Empty,
        };
    }

    private static string Truncate(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return string.Empty;
        }

        return text.Length <= MaxTooltipChars ? text : text[..MaxTooltipChars];
    }

    private static IntPtr StaticWndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
    {
        var host = _current;
        if (host is not null)
        {
            var handled = host.HandleMessage(hWnd, msg, lParam);
            if (handled)
            {
                return IntPtr.Zero;
            }
        }

        return NativeMethods.DefWindowProcW(hWnd, msg, wParam, lParam);
    }

    private bool HandleMessage(IntPtr hWnd, uint msg, IntPtr lParam)
    {
        if (msg == NativeMethods.TrayCallbackMessage)
        {
            var evt = (uint)(lParam.ToInt64() & 0xFFFF);
            if (evt == NativeMethods.WmLButtonUp)
            {
                DebugLog.Write("Tray left event");
                Dispatcher.UIThread.Post(() =>
                {
                    if (!_disposed) LeftClicked?.Invoke();
                });
                return true;
            }

            if (evt is NativeMethods.WmRButtonUp or NativeMethods.WmContextMenu)
            {
                // The shell's callback runs on the UI thread; sample the cursor
                // now, then post the menu work to the dispatcher.
                if (NativeMethods.GetCursorPos(out var point))
                {
                    DebugLog.Write($"Tray right event 0x{evt:X} cursor={point.X},{point.Y}");
                    Dispatcher.UIThread.Post(() =>
                    {
                        if (!_disposed) RightClicked?.Invoke(point);
                    });
                }

                return true;
            }

            return true;
        }

        if (_taskbarCreated != 0 && msg == _taskbarCreated)
        {
            _iconAdded = false;
            TryAddIcon();
            return true;
        }

        return false;
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (_iconAdded && _hwnd != IntPtr.Zero)
        {
            var data = BuildData();
            data.UFlags = 0;
            NativeMethods.Shell_NotifyIconW(NativeMethods.NimDelete, ref data);
            _iconAdded = false;
        }

        if (_hwnd != IntPtr.Zero)
        {
            NativeMethods.DestroyWindow(_hwnd);
            _hwnd = IntPtr.Zero;
        }

        if (_ownsIcon && _hIcon != IntPtr.Zero)
        {
            NativeMethods.DestroyIcon(_hIcon);
        }

        _hIcon = IntPtr.Zero;
        _ownsIcon = false;
        if (ReferenceEquals(_current, this))
        {
            _current = null;
        }
    }
}
