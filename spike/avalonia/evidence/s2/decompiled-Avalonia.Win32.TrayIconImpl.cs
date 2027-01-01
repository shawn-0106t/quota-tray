using System;
using System.Collections.Generic;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.LogicalTree;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Win32.Interop;

namespace Avalonia.Win32;

internal class TrayIconImpl : ITrayIconImpl, IDisposable
{
	/// <summary>
	/// Custom Win32 window messages for the NotifyIcon
	/// </summary>
	private enum CustomWindowsMessage : uint
	{
		WM_TRAYICON = 33792u,
		WM_TRAYMOUSE = 2048u
	}

	private class TrayIconMenuFlyoutPresenter : MenuFlyoutPresenter
	{
		protected override Type StyleKeyOverride => typeof(MenuFlyoutPresenter);

		public override void Close()
		{
			TrayPopupRoot trayPopupRoot = this.FindLogicalAncestorOfType<TrayPopupRoot>();
			if (trayPopupRoot != null)
			{
				SelectedIndex = -1;
				trayPopupRoot.Close();
			}
		}

		protected internal override Control CreateContainerForItemOverride(object? item, int index, object? recycleKey)
		{
			return NativeMenuBarPresenter.CreateContainerForNativeItem(item, index, recycleKey) ?? base.CreateContainerForItemOverride(item, index, recycleKey);
		}
	}

	private class TrayPopupRoot : Window
	{
		private class TrayIconManagedPopupPositionerPopupImplHelper : IManagedPopupPositionerPopup, IDisposable
		{
			private readonly Action<PixelPoint, Size, double> _moveResize;

			private readonly Window _hiddenWindow;

			public IReadOnlyList<ManagedPopupPositionerScreenInfo> Screens => _hiddenWindow.Screens.All.Select((Screen s) => new ManagedPopupPositionerScreenInfo(s.Bounds.ToRect(1.0), s.Bounds.ToRect(1.0))).ToArray();

			public Rect ParentClientAreaScreenGeometry
			{
				get
				{
					Screen primary = _hiddenWindow.Screens.Primary;
					if ((object)primary != null)
					{
						PixelPoint topLeft = primary.Bounds.TopLeft;
						PixelSize size = primary.Bounds.Size;
						return new Rect(topLeft.X, topLeft.Y, (double)size.Width * primary.Scaling, (double)size.Height * primary.Scaling);
					}
					return default;
				}
			}

			public double Scaling => _hiddenWindow.Screens.Primary?.Scaling ?? 1.0;

			public TrayIconManagedPopupPositionerPopupImplHelper(Action<PixelPoint, Size, double> moveResize)
			{
				_moveResize = moveResize;
				_hiddenWindow = new Window();
			}

			public void MoveAndResize(Point devicePoint, Size virtualSize)
			{
				_moveResize(new PixelPoint((int)devicePoint.X, (int)devicePoint.Y), virtualSize, Scaling);
			}

			public void Dispose()
			{
				_hiddenWindow.Close();
			}
		}

		private readonly ManagedPopupPositioner _positioner;

		private readonly TrayIconManagedPopupPositionerPopupImplHelper _positionerHelper;

		public TrayPopupRoot()
		{
			_positionerHelper = new TrayIconManagedPopupPositionerPopupImplHelper(MoveResize);
			_positioner = new ManagedPopupPositioner(_positionerHelper);
			Topmost = true;
			Deactivated += TrayPopupRoot_Deactivated;
			ShowInTaskbar = false;
			ShowActivated = true;
		}

		private void TrayPopupRoot_Deactivated(object? sender, EventArgs e)
		{
			Close();
		}

		protected override void OnClosed(EventArgs e)
		{
			base.OnClosed(e);
			_positionerHelper.Dispose();
		}

		private void MoveResize(PixelPoint position, Size size, double scaling)
		{
			IWindowImpl platformImpl = PlatformImpl;
			if (platformImpl != null)
			{
				platformImpl.Move(position);
				platformImpl.Resize(size, WindowResizeReason.Layout);
			}
		}

		protected override void ArrangeCore(Rect finalRect)
		{
			base.ArrangeCore(finalRect);
			_positioner.Update(new PopupPositionerParameters
			{
				Anchor = PopupAnchor.TopLeft,
				Gravity = PopupGravity.BottomRight,
				AnchorRectangle = new Rect(Position.ToPoint(Screens.Primary?.Scaling ?? 1.0), new Size(1.0, 1.0)),
				Size = finalRect.Size,
				ConstraintAdjustment = (PopupPositionerConstraintAdjustment.FlipX | PopupPositionerConstraintAdjustment.FlipY)
			});
		}
	}

	private static Win32Icon? s_emptyIcon;

	private readonly int _uniqueId;

	private static int s_nextUniqueId;

	private static nint s_taskBarMonitor;

	private bool _iconAdded;

	private IconImpl? _iconImpl;

	private bool _iconStale;

	private Win32Icon? _icon;

	private string? _tooltipText;

	private readonly Win32NativeToManagedMenuExporter _exporter;

	private static readonly Dictionary<int, TrayIconImpl> s_trayIcons = new Dictionary<int, TrayIconImpl>();

	private bool _disposedValue;

	private static readonly uint WM_TASKBARCREATED = UnmanagedMethods.RegisterWindowMessage("TaskbarCreated");

	public Action? OnClicked { get; set; }

	public INativeMenuExporter MenuExporter => _exporter;

	internal static void ChangeWindowMessageFilter(nint hWnd)
	{
		UnmanagedMethods.ChangeWindowMessageFilterEx(hWnd, WM_TASKBARCREATED, UnmanagedMethods.MessageFilterFlag.MSGFLT_ALLOW, IntPtr.Zero);
	}

	public TrayIconImpl()
	{
		FindTaskBarMonitor();
		_exporter = new Win32NativeToManagedMenuExporter();
		_uniqueId = ++s_nextUniqueId;
		s_trayIcons.Add(_uniqueId, this);
	}

	internal static void ProcWnd(nint hWnd, uint msg, nint wParam, nint lParam)
	{
		switch (msg)
		{
		case 2048u:
		{
			if (s_trayIcons.TryGetValue(((IntPtr)wParam).ToInt32(), out TrayIconImpl value))
			{
				value.WndProc(hWnd, msg, wParam, lParam);
			}
			return;
		}
		case 126u:
			FindTaskBarMonitor();
			{
				foreach (TrayIconImpl value2 in s_trayIcons.Values)
				{
					if (value2._iconAdded)
					{
						value2._iconStale = true;
						value2.UpdateIcon();
					}
				}
				return;
			}
		}
		if (msg != WM_TASKBARCREATED)
		{
			return;
		}
		FindTaskBarMonitor();
		foreach (TrayIconImpl value3 in s_trayIcons.Values)
		{
			if (value3._iconAdded)
			{
				value3.UpdateIcon(remove: true);
				value3.UpdateIcon();
			}
		}
	}

	/// <inheritdoc />
	public void SetIcon(IWindowIconImpl? icon)
	{
		_iconImpl = (IconImpl)icon;
		_iconStale = true;
		UpdateIcon(!_iconAdded);
	}

	/// <inheritdoc />
	public void SetIsVisible(bool visible)
	{
		UpdateIcon(!visible);
	}

	/// <inheritdoc />
	public void SetToolTipText(string? text)
	{
		_tooltipText = text;
		UpdateIcon(!_iconAdded);
	}

	private static void FindTaskBarMonitor()
	{
		UnmanagedMethods.APPBARDATA lpData = new UnmanagedMethods.APPBARDATA();
		if (UnmanagedMethods.SHAppBarMessage(AppBarMessage.ABM_GETTASKBARPOS, ref lpData) != 0)
		{
			s_taskBarMonitor = UnmanagedMethods.MonitorFromPoint(new UnmanagedMethods.POINT
			{
				X = lpData.rc.left,
				Y = lpData.rc.top
			}, UnmanagedMethods.MONITOR.MONITOR_DEFAULTTOPRIMARY);
		}
	}

	private void UpdateIcon(bool remove = false)
	{
		Win32Icon win32Icon = null;
		if (_iconStale && _iconImpl != null)
		{
			double taskBarMonScalingOrDefault = GetTaskBarMonScalingOrDefault();
			win32Icon = _iconImpl.LoadSmallIcon(taskBarMonScalingOrDefault);
		}
		NOTIFYICONDATA nOTIFYICONDATA = new NOTIFYICONDATA
		{
			hWnd = Win32Platform.Instance.Handle,
			uID = _uniqueId
		};
		if (!remove)
		{
			nOTIFYICONDATA.uFlags = NIF.MESSAGE | NIF.ICON | NIF.TIP;
			nOTIFYICONDATA.uCallbackMessage = 2048;
			nOTIFYICONDATA.hIcon = (_iconStale ? win32Icon : _icon)?.Handle ?? GetOrCreateEmptyIcon().Handle;
			nOTIFYICONDATA.szTip = _tooltipText ?? "";
			if (!_iconAdded)
			{
				UnmanagedMethods.Shell_NotifyIcon(NIM.ADD, nOTIFYICONDATA);
				_iconAdded = true;
			}
			else
			{
				UnmanagedMethods.Shell_NotifyIcon(NIM.MODIFY, nOTIFYICONDATA);
			}
		}
		else
		{
			nOTIFYICONDATA.uFlags = (NIF)0u;
			UnmanagedMethods.Shell_NotifyIcon(NIM.DELETE, nOTIFYICONDATA);
			_iconAdded = false;
		}
		if (_iconStale)
		{
			_icon?.Dispose();
			_icon = win32Icon;
			_iconStale = false;
		}
	}

	private static Win32Icon GetOrCreateEmptyIcon()
	{
		if (s_emptyIcon == null)
		{
			using WriteableBitmap bitmap = new WriteableBitmap(new PixelSize(32, 32), new Vector(96.0, 96.0), PixelFormats.Bgra8888, AlphaFormat.Unpremul);
			s_emptyIcon = new Win32Icon(bitmap);
		}
		return s_emptyIcon;
	}

	private double GetTaskBarMonScalingOrDefault()
	{
		if (UnmanagedMethods.GetDpiForMonitorAvailable && UnmanagedMethods.GetDpiForMonitor(s_taskBarMonitor, UnmanagedMethods.MONITOR_DPI_TYPE.MDT_EFFECTIVE_DPI, out var dpiX, out var _) == 0)
		{
			return (double)dpiX / 96.0;
		}
		return 1.0;
	}

	private nint WndProc(nint hWnd, uint msg, nint wParam, nint lParam)
	{
		if (msg == 2048)
		{
			switch (((IntPtr)lParam).ToInt32())
			{
			case 514:
				OnClicked?.Invoke();
				break;
			case 517:
				OnRightClicked();
				break;
			}
			return IntPtr.Zero;
		}
		return UnmanagedMethods.DefWindowProc(hWnd, msg, wParam, lParam);
	}

	private void OnRightClicked()
	{
		NativeMenu nativeMenu = _exporter.GetNativeMenu();
		if (nativeMenu != null && nativeMenu.Items.Count != 0)
		{
			TrayPopupRoot trayPopupRoot = new TrayPopupRoot();
			trayPopupRoot.Name = "AvaloniaTrayPopupRoot_" + _tooltipText;
			trayPopupRoot.WindowDecorations = WindowDecorations.None;
			trayPopupRoot.SizeToContent = SizeToContent.WidthAndHeight;
			trayPopupRoot.Background = null;
			trayPopupRoot.TransparencyLevelHint = new WindowTransparencyLevel[1] { WindowTransparencyLevel.Transparent };
			trayPopupRoot.Content = new TrayIconMenuFlyoutPresenter
			{
				ItemsSource = nativeMenu.Items
			};
			UnmanagedMethods.GetCursorPos(out var lpPoint);
			trayPopupRoot.Position = new PixelPoint(lpPoint.X, lpPoint.Y);
			trayPopupRoot.Show();
		}
	}

	protected virtual void Dispose(bool disposing)
	{
		if (!_disposedValue)
		{
			UpdateIcon(remove: true);
			s_trayIcons.Remove(_uniqueId);
			_icon?.Dispose();
			_icon = null;
			_disposedValue = true;
		}
	}

	~TrayIconImpl()
	{
		Dispose(disposing: false);
	}

	public void Dispose()
	{
		Dispose(disposing: true);
		GC.SuppressFinalize(this);
	}
}
