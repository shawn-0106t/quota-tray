using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using QuotaTray.Avalonia.Core;
using QuotaTray.Avalonia.Models;
using QuotaTray.Avalonia.Platform;
using QuotaTray.Avalonia.Views;

namespace QuotaTray.Avalonia;

/// <summary>
/// Owns the tray-only lifetime, the single tray icon, the menu window and the
/// S3 live refresh loop. Tauri's multi-process backend is replaced here by
/// running the existing QuotaTray.exe self-checks and mapping their JSON; no
/// credential access or networking lives in this process.
/// </summary>
public sealed class AppController : IDisposable
{
    private const string DefaultTooltip = "Quota Tray\nKimi --\nDeepSeek --";
    private const string ConsoleUrl = "https://www.kimi.com/code/console?from=kfc_overview_topbar";
    private const int TrayRetryCount = 15;

    private readonly IClassicDesktopStyleApplicationLifetime _lifetime;
    private readonly AppOptions _options;
    private readonly MainWindow _main;
    private readonly MenuWindow _menu;
    private readonly CancellationTokenSource _cts = new();
    private readonly ProbeClient? _probes;

    private TrayIconHost? _tray;
    private DispatcherTimer? _trayRetryTimer;
    private int _trayAttempts;
    private bool _refreshing;
    private bool _refreshQueued;
    private bool _exiting;
    private bool _disposed;

    private QuotaResult? _lastKimi;
    private DeepseekResult? _lastDeepSeek;
    private string _lastCurrency = "CNY";

    public AppController(
        IClassicDesktopStyleApplicationLifetime lifetime,
        AppOptions options,
        MainWindow main,
        MenuWindow menu)
    {
        _lifetime = lifetime;
        _options = options;
        _main = main;
        _menu = menu;

        _main.RefreshRequested += () => TriggerRefresh();
        _main.ExitRequested += Exit;
        _main.ConsoleRequested += OpenConsole;

        _menu.OpenRequested += () => _main.ShowPanel();
        _menu.RefreshRequested += () => TriggerRefresh();
        _menu.ExitRequested += Exit;

        if (options.Source == PanelDataSource.Live)
        {
            _probes = new ProbeClient(new ProcessProbeRunner());
        }
    }

    public void Start()
    {
        DebugLog.Write(
            $"Start source={_options.Source} show={_options.ShowOnStart} report={(_options.ReportPath is not null)}");
        var iconPath = Path.Combine(AppContext.BaseDirectory, "Assets", "tray.ico");
        try
        {
            _tray = new TrayIconHost(iconPath, DefaultTooltip);
        }
        catch (Exception ex)
        {
            // A tray-only shell without its hidden message window has no entry
            // point; fail closed instead of leaving an invisible process behind.
            DebugLog.Write("Tray creation failed: " + ex);
            Dispatcher.UIThread.Post(Exit, DispatcherPriority.Background);
            return;
        }

        DebugLog.Write($"Tray created hwnd=0x{_tray.Handle.ToInt64():X} added={_tray.IsIconAdded}");
        _tray.LeftClicked += OnTrayLeftClicked;
        _tray.RightClicked += OnTrayRightClicked;

        if (!_tray.IsIconAdded)
        {
            StartTrayRetry();
        }

        if (_probes is not null)
        {
            TriggerRefresh();
        }

        if (_options.ShowOnStart)
        {
            // The tray-only shell has no MainWindow auto-show; --show (DEBUG)
            // opens the panel once the dispatcher is pumping.
            Dispatcher.UIThread.Post(
                () =>
                {
                    try
                    {
                        _main.ShowPanel();
                        DebugLog.Write("ShowOnStart returned");
                    }
                    catch (Exception ex)
                    {
                        DebugLog.Write("ShowOnStart failed: " + ex);
                    }
                },
                DispatcherPriority.Background);
        }
    }

    private void StartTrayRetry()
    {
        _trayAttempts = 0;
        _trayRetryTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
        _trayRetryTimer.Tick += (_, _) =>
        {
            _trayAttempts++;
            if (_tray is not null && _tray.TryAddIcon())
            {
                StopTrayRetry();
            }
            else if (_trayAttempts >= TrayRetryCount)
            {
                StopTrayRetry();
                // A tray-only app without a tray icon has no entry point.
                Exit();
            }
        };
        _trayRetryTimer.Start();
    }

    private void StopTrayRetry()
    {
        if (_trayRetryTimer is not null)
        {
            _trayRetryTimer.Stop();
            _trayRetryTimer = null;
        }
    }

    private void OnTrayLeftClicked()
    {
        if (_exiting)
        {
            return;
        }

        if (_main.IsPanelOpen)
        {
            // Still visible while the hide animation runs: Tauri's toggle sees
            // the window as visible and starts/continues the hide (idempotent).
            _main.HidePanel();
            return;
        }

        // Same 300ms guard as Tauri: the click that caused the blur-hide must
        // not immediately reopen the panel on mouse-up.
        if ((DateTime.UtcNow - _main.LastHideUtc).TotalMilliseconds < 300)
        {
            return;
        }

        _main.ShowPanel();
    }

    private void OnTrayRightClicked(NativeMethods.Point cursorPhysical)
    {
        if (_exiting)
        {
            return;
        }

        DebugLog.Write($"OnTrayRightClicked {cursorPhysical.X},{cursorPhysical.Y}");
        _menu.ShowAtCursor(cursorPhysical);
    }

    public void TriggerRefresh()
    {
        if (_exiting || _probes is null)
        {
            return;
        }

        if (_refreshing)
        {
            _refreshQueued = true;
            return;
        }

        _ = RefreshLoopAsync();
    }

    private async Task RefreshLoopAsync()
    {
        _refreshing = true;
        try
        {
            do
            {
                _refreshQueued = false;
                await RefreshOnceAsync().ConfigureAwait(false);
            }
            while (_refreshQueued && !_exiting && !_cts.IsCancellationRequested);
        }
        finally
        {
            _refreshing = false;
        }
    }

    private async Task RefreshOnceAsync()
    {
        if (_probes is null)
        {
            return;
        }

        var ct = _cts.Token;
        Task<QuotaResult> kimiTask = _probes.FetchKimiResultAsync(ct);
        Task<DeepseekResult> deepSeekTask = _probes.FetchDeepSeekResultAsync(ct);
        try
        {
            await Task.WhenAll(kimiTask, deepSeekTask).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (ct.IsCancellationRequested || _exiting)
        {
            return;
        }

        QuotaResult freshKimi = kimiTask.Result;
        QuotaResult shownKimi = freshKimi.FillMissingFrom(_lastKimi);
        DeepseekResult freshDeepSeek = deepSeekTask.Result;
        var (shownDeepSeek, _) = freshDeepSeek.FillMissingFrom(_lastDeepSeek);
        var now = DateTimeOffset.Now;
        KimiPanelData kimiData = PanelDataFactory.FromKimi(shownKimi, now);
        var (deepSeekData, currency) = PanelDataFactory.FromDeepSeek(shownDeepSeek, _lastCurrency, now);
        string tooltip = TrayTooltip.Compose(shownKimi, shownDeepSeek);
        _lastKimi = shownKimi;
        _lastDeepSeek = shownDeepSeek;
        _lastCurrency = currency;
        DebugLog.Write("Tooltip: " + tooltip.Replace('\n', '|'));

        Dispatcher.UIThread.Post(() =>
        {
            if (_exiting || _disposed)
            {
                return;
            }

            _main.ApplyData(kimiData, deepSeekData);
            _tray?.UpdateTooltip(tooltip);
        });
    }

    private void OpenConsole()
    {
        try
        {
            Process.Start(new ProcessStartInfo(ConsoleUrl) { UseShellExecute = true });
        }
        catch (Exception)
        {
            // Baseline: never show an error dialog; a failed launch is silent.
        }
    }

    public void Exit()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;
        StopTrayRetry();
        _cts.Cancel();
        DisposeTray();

        try
        {
            _main.AllowClose();
            _menu.AllowClose();
            _main.Close();
            _menu.Close();
        }
        catch (Exception)
        {
            // Best-effort window teardown before the lifetime shutdown.
        }

        _lifetime.Shutdown();
    }

    private void DisposeTray()
    {
        if (_tray is not null)
        {
            _tray.LeftClicked -= OnTrayLeftClicked;
            _tray.RightClicked -= OnTrayRightClicked;
            _tray.Dispose();
            _tray = null;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _exiting = true;
        StopTrayRetry();
        _cts.Cancel();
        DisposeTray();
        _cts.Dispose();
    }
}
