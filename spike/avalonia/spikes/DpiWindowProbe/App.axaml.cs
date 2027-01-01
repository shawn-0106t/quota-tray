using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Layout;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Avalonia.Threading;

namespace DpiWindowProbe;

public partial class ProbeApp : Application
{
    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
    }

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            // Opaque, neutral backdrop shown behind the transparent probe so
            // the screenshot does not capture the user's real desktop windows.
            new BackdropWindow().Show();
            desktop.MainWindow = new ProbeWindow(ProbeOptions.FromCommandLine());
            desktop.ShutdownMode = ShutdownMode.OnMainWindowClose;
        }

        base.OnFrameworkInitializationCompleted();
    }
}

internal sealed class BackdropWindow : Window
{
    public BackdropWindow()
    {
        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        CanResize = false;
        ShowInTaskbar = false;
        Topmost = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Width = 640;
        Height = 520;
        Background = new LinearGradientBrush
        {
            StartPoint = new RelativePoint(0, 0, RelativeUnit.Relative),
            EndPoint = new RelativePoint(1, 1, RelativeUnit.Relative),
            GradientStops =
            {
                new GradientStop(Color.Parse("#53657F"), 0),
                new GradientStop(Color.Parse("#C9D2DF"), 1),
            },
        };
        Content = new TextBlock
        {
            Text = "S2 DPI probe backdrop",
            FontSize = 18,
            FontFamily = new FontFamily("Segoe UI, Microsoft YaHei UI, Microsoft YaHei"),
            Foreground = new SolidColorBrush(Color.Parse("#CCFFFFFF")),
            Margin = new Thickness(32),
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
        };
        Opened += (_, _) =>
        {
            var primary = Screens.Primary;
            if (primary is null)
            {
                return;
            }

            var s = primary.Scaling;
            var wa = primary.WorkingArea;
            Position = new PixelPoint(
                wa.Right - (int)Math.Round(Width * s),
                wa.Bottom - (int)Math.Round(Height * s));
        };
    }
}
