using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Windows.Input;
using Avalonia.Controls.Platform;
using Avalonia.Data;
using Avalonia.Platform;
using Avalonia.Reactive;
using Avalonia.Threading;

namespace Avalonia.Controls;

public class TrayIcon : AvaloniaObject, INativeMenuExporterProvider, IDisposable
{
	private ITrayIconImpl? _impl;

	private bool _isAttached;

	private bool _isDisposed;

	/// <summary>
	/// Defines the <see cref="P:Avalonia.Controls.TrayIcon.Command" /> property.
	/// </summary>
	public static readonly StyledProperty<ICommand?> CommandProperty;

	/// <summary>
	/// Defines the <see cref="P:Avalonia.Controls.TrayIcon.CommandParameter" /> property.
	/// </summary>
	public static readonly StyledProperty<object?> CommandParameterProperty;

	/// <summary>
	/// Defines the <see cref="T:Avalonia.Controls.TrayIcons" /> attached property.
	/// </summary>
	public static readonly AttachedProperty<TrayIcons?> IconsProperty;

	/// <summary>
	/// Defines the <see cref="P:Avalonia.Controls.TrayIcon.Menu" /> property.
	/// </summary>
	public static readonly StyledProperty<NativeMenu?> MenuProperty;

	/// <summary>
	/// Defines the <see cref="P:Avalonia.Controls.TrayIcon.Icon" /> property.
	/// </summary>
	public static readonly StyledProperty<WindowIcon?> IconProperty;

	/// <summary>
	/// Defines the <see cref="P:Avalonia.Controls.TrayIcon.ToolTipText" /> property.
	/// </summary>
	public static readonly StyledProperty<string?> ToolTipTextProperty;

	/// <summary>
	/// Defines the <see cref="P:Avalonia.Controls.TrayIcon.IsVisible" /> property.
	/// </summary>
	public static readonly StyledProperty<bool> IsVisibleProperty;

	/// <summary>
	/// Gets or sets the <see cref="P:Avalonia.Controls.TrayIcon.Command" /> property of a TrayIcon.
	/// </summary>
	public ICommand? Command
	{
		get
		{
			return GetValue(CommandProperty);
		}
		set
		{
			SetValue(CommandProperty, value);
		}
	}

	/// <summary>
	/// Gets or sets the parameter to pass to the <see cref="P:Avalonia.Controls.TrayIcon.Command" /> property of a
	/// <see cref="T:Avalonia.Controls.TrayIcon" />.
	/// </summary>
	public object? CommandParameter
	{
		get
		{
			return GetValue(CommandParameterProperty);
		}
		set
		{
			SetValue(CommandParameterProperty, value);
		}
	}

	/// <summary>
	/// Gets or sets the Menu of the TrayIcon.
	/// </summary>
	public NativeMenu? Menu
	{
		get
		{
			return GetValue(MenuProperty);
		}
		set
		{
			SetValue(MenuProperty, value);
		}
	}

	/// <summary>
	/// Gets or sets the icon of the TrayIcon.
	/// </summary>
	public WindowIcon? Icon
	{
		get
		{
			return GetValue(IconProperty);
		}
		set
		{
			SetValue(IconProperty, value);
		}
	}

	/// <summary>
	/// Gets or sets the tooltip text of the TrayIcon.
	/// </summary>
	public string? ToolTipText
	{
		get
		{
			return GetValue(ToolTipTextProperty);
		}
		set
		{
			SetValue(ToolTipTextProperty, value);
		}
	}

	/// <summary>
	/// Gets or sets the visibility of the TrayIcon.
	/// </summary>
	public bool IsVisible
	{
		get
		{
			return GetValue(IsVisibleProperty);
		}
		set
		{
			SetValue(IsVisibleProperty, value);
		}
	}

	public INativeMenuExporter? NativeMenuExporter => _impl?.MenuExporter;

	internal ITrayIconImpl? Impl => _impl;

	/// <summary>
	/// Raised when the TrayIcon is clicked.
	/// Note, this is only supported on Win32 and some Linux DEs, 
	/// on OSX this event is not raised.
	/// </summary>
	public event EventHandler? Clicked;

	static TrayIcon()
	{
		CommandProperty = Button.CommandProperty.AddOwner<TrayIcon>(new StyledPropertyMetadata<ICommand>(default, BindingMode.Default, null, enableDataValidation: true));
		CommandParameterProperty = Button.CommandParameterProperty.AddOwner<TrayIcon>();
		IconsProperty = AvaloniaProperty.RegisterAttached<TrayIcon, Application, TrayIcons>("Icons");
		MenuProperty = AvaloniaProperty.Register<TrayIcon, NativeMenu>("Menu");
		IconProperty = Window.IconProperty.AddOwner<TrayIcon>();
		ToolTipTextProperty = AvaloniaProperty.Register<TrayIcon, string>("ToolTipText");
		IsVisibleProperty = Visual.IsVisibleProperty.AddOwner<TrayIcon>();
		IconsProperty.Changed.Subscribe((AvaloniaPropertyChangedEventArgs<TrayIcons> args) =>
		{
			if (args.Sender is Application)
			{
				if (args.OldValue.Value != null)
				{
					args.OldValue.Value.CollectionChanged -= Icons_CollectionChanged;
					DetachIcons(args.OldValue.Value);
				}
				if (args.NewValue.Value != null)
				{
					args.NewValue.Value.CollectionChanged += Icons_CollectionChanged;
					AttachIcons(args.NewValue.Value);
				}
				return;
			}
			throw new InvalidOperationException("TrayIcon.Icons must be set on the Application.");
		});
		Avalonia.Threading.Dispatcher.UIThread.ShutdownStarted += ShutdownStarted;
	}

	public static void SetIcons(Application o, TrayIcons? trayIcons)
	{
		o.SetValue(IconsProperty, trayIcons);
	}

	public static TrayIcons? GetIcons(Application o)
	{
		return o.GetValue(IconsProperty);
	}

	private static void ShutdownStarted(object? sender, EventArgs? e)
	{
		TrayIcons icons = GetIcons(Application.Current ?? throw new InvalidOperationException("Application not yet initialized."));
		if (icons != null)
		{
			DisposeIcons(icons);
		}
	}

	private static void Icons_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
	{
		if (e.Action != NotifyCollectionChangedAction.Move)
		{
			if (e.OldItems != null)
			{
				DetachIcons(e.OldItems.Cast<TrayIcon>());
			}
			if (e.NewItems != null)
			{
				AttachIcons(e.NewItems.Cast<TrayIcon>());
			}
		}
	}

	private static void AttachIcons(IEnumerable<TrayIcon> icons)
	{
		foreach (TrayIcon icon in icons)
		{
			icon.Attach();
		}
	}

	private static void DetachIcons(IEnumerable<TrayIcon> icons)
	{
		foreach (TrayIcon icon in icons)
		{
			icon.Detach();
		}
	}

	private static void DisposeIcons(IEnumerable<TrayIcon> icons)
	{
		foreach (TrayIcon icon in icons)
		{
			icon.Dispose();
		}
	}

	private void Attach()
	{
		if (_isAttached || _isDisposed)
		{
			return;
		}
		_isAttached = true;
		_impl = PlatformManager.CreateTrayIcon();
		if (_impl == null)
		{
			return;
		}
		_impl.SetIsVisible(visible: false);
		_impl.OnClicked = () =>
		{
			Clicked?.Invoke(this, EventArgs.Empty);
			ICommand? command = Command;
			if (command != null && command.CanExecute(CommandParameter))
			{
				Command.Execute(CommandParameter);
			}
		};
		_impl.SetIcon(Icon?.PlatformImpl);
		_impl.SetToolTipText(ToolTipText);
		_impl.MenuExporter?.SetNativeMenu(Menu);
		if (_impl is ITrayIconWithIsTemplateImpl trayIconWithIsTemplateImpl)
		{
			trayIconWithIsTemplateImpl.SetIsTemplateIcon(MacOSProperties.GetIsTemplateIcon(this));
		}
		_impl.SetIsVisible(IsVisible);
	}

	private void Detach()
	{
		if (_isAttached)
		{
			_isAttached = false;
			_impl?.Dispose();
			_impl = null;
		}
	}

	/// <inheritdoc />
	protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
	{
		base.OnPropertyChanged(change);
		if (change.Property == IconProperty)
		{
			_impl?.SetIcon(Icon?.PlatformImpl);
		}
		else if (change.Property == IsVisibleProperty)
		{
			_impl?.SetIsVisible(change.GetNewValue<bool>());
		}
		else if (change.Property == ToolTipTextProperty)
		{
			_impl?.SetToolTipText(change.GetNewValue<string>());
		}
		else if (change.Property == MenuProperty)
		{
			_impl?.MenuExporter?.SetNativeMenu(change.GetNewValue<NativeMenu>());
		}
	}

	/// <summary>
	/// Disposes the tray icon (removing it from the tray area).
	/// </summary>
	public void Dispose()
	{
		if (!_isDisposed)
		{
			_isDisposed = true;
			Detach();
			GC.SuppressFinalize(this);
		}
	}
}
