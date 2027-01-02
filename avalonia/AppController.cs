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
/// S3 live refresh loop, plus the S4 secondary windows (settings, skills), the
/// runtime theme switch and the WebView2 sign-in PoC host launcher. Tauri's
/// multi-process backend is replaced here by running the existing
/// QuotaTray.exe self-checks and mapping their JSON; no credential access or
/// networking lives in this process.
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
    private readonly SettingsWindow _settings;
    private readonly SkillsWindow _skills;
    private readonly ThemeController _theme;
    private readonly string _stateDirectory;
    private readonly CancellationTokenSource _cts = new();
    private readonly ProbeClient? _probes;

    private ExperimentSettings _settingsData;
    private TrayIconHost? _tray;
    private DispatcherTimer? _trayRetryTimer;
    private int _trayAttempts;
    private bool _refreshing;
    private bool _refreshQueued;
    private bool _settingsOpen;
    private bool _skillsOpen;
    private Process? _loginHost;
    private bool _exiting;
    private bool _disposed;

    private QuotaResult? _lastKimi;
    private DeepseekResult? _lastDeepSeek;
    private string _lastCurrency = "CNY";

    public AppController(
        IClassicDesktopStyleApplicationLifetime lifetime,
        AppOptions options,
        MainWindow main,
        MenuWindow menu,
        SettingsWindow settings,
        SkillsWindow skills,
        ThemeController theme,
        string stateDirectory,
        ExperimentSettings settingsData)
    {
        _lifetime = lifetime;
        _options = options;
        _main = main;
        _menu = menu;
        _settings = settings;
        _skills = skills;
        _theme = theme;
        _stateDirectory = stateDirectory;
        _settingsData = settingsData.Normalized();

        _main.RefreshRequested += () => TriggerRefresh();
        _main.ExitRequested += Exit;
        _main.ConsoleRequested += OpenConsole;
        _main.SettingsRequested += OpenSettings;
        _main.TabChanged += OnTabChanged;

        _menu.OpenRequested += () => _main.ShowPanel();
        _menu.RefreshRequested += () => TriggerRefresh();
        _menu.SettingsRequested += OpenSettings;
        _menu.SkillsRequested += OpenSkills;
        _menu.ExitRequested += Exit;

        _settings.SaveRequested += SaveSettings;
        _settings.CloseRequested += CloseSettings;
        _settings.OpenLoginRequested += OpenLoginHost;
        _skills.CloseRequested += CloseSkills;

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

        if (_options.OpenOnStart is { } openOnStart)
        {
            // DEBUG harness hook (--open settings|skills|login, comma-separated):
            // open the requested secondary window(s) once the shell is up.
            Dispatcher.UIThread.Post(
                () =>
                {
                    try
                    {
                        foreach (string token in openOnStart.Split(',', StringSplitOptions.RemoveEmptyEntries))
                        {
                            switch (token)
                            {
                                case "settings":
                                    OpenSettings();
                                    break;
                                case "skills":
                                    OpenSkills();
                                    break;
                                case "login":
                                    OpenLoginHost();
                                    break;
                                case "menu":
                                    OpenMenuDebug();
                                    break;
                            }
                        }

                        DebugLog.Write("OpenOnStart " + openOnStart);
                    }
                    catch (Exception ex)
                    {
                        DebugLog.Write("OpenOnStart failed: " + ex);
                    }
                },
                DispatcherPriority.Background);
        }
    }

    // ------------------------------------------------------------------
    // S4 secondary windows (settings / skills) and theme persistence
    // ------------------------------------------------------------------

    private void OpenSettings()
    {
        if (_exiting)
        {
            return;
        }

        _settingsOpen = true;
        _main.SetChildWindowOpen(_settingsOpen || _skillsOpen);
        _settings.ShowSettings(_settingsData);
        DebugLog.Write("Settings opened");
    }

    private void CloseSettings()
    {
        _settings.HideWindow();
        _settingsOpen = false;
        _main.SetChildWindowOpen(_settingsOpen || _skillsOpen);
        DebugLog.Write("Settings closed");
        _ = CollapsePanelAfterSettingsCloseAsync();
    }

    /// <summary>
    /// panel.rs::collapse_after_settings_close: the panel's blur was suppressed
    /// while the sheet was up and hiding the sheet produces no new blur, so
    /// check a beat later (Windows usually hands focus back first) and hide the
    /// panel when it is visible and did not regain focus.
    /// </summary>
    private async Task CollapsePanelAfterSettingsCloseAsync()
    {
        await Task.Delay(150);
        Dispatcher.UIThread.Post(() =>
        {
            // --no-autohide is a hard contract: no automatic hide path may run,
            // not even this post-settings-close settle check.
            if (_options.DisableAutoHide || _exiting || _disposed || _settingsOpen || _skillsOpen)
            {
                return;
            }

            if (!_main.IsPanelOpen || _main.IsActive)
            {
                return;
            }

            _main.HidePanel();
            DebugLog.Write("Panel collapsed after settings close");
        });
    }

    private void SaveSettings(ExperimentSettings requested)
    {
        if (_exiting)
        {
            return;
        }

        // ActiveTab is owned by the tab-switch path below (set_active_tab in
        // the shipped app); saving the sheet must not overwrite it with a
        // DEBUG --tab override or with an untouched default.
        ExperimentSettings toSave = (requested with { ActiveTab = _settingsData.ActiveTab }).Normalized();
        if (!SettingsStore.Save(_stateDirectory, toSave))
        {
            _settings.ShowSaveError("Could not save settings. Nothing was changed.");
            DebugLog.Write("SaveSettings failed");
            return;
        }

        _settingsData = toSave;
        _theme.SetConfiguredTheme(toSave.Theme);
        DebugLog.Write(
            $"SaveSettings theme={toSave.Theme} interval={toSave.RefreshMinutes} " +
            $"autostart={toSave.AutoStart} tab={toSave.ActiveTab}");
        CloseSettings();
    }

    /// <summary>
    /// The shipped app's set_active_tab (lib.rs): switching the panel tab
    /// persists only ActiveTab, immediately, without touching the other
    /// preferences. A debug --tab override only pins startup; it is never
    /// written back by this path or by Save settings.
    /// </summary>
    private void OnTabChanged(ProviderTab tab)
    {
        if (_exiting || _disposed)
        {
            return;
        }

        string active = tab == ProviderTab.DeepSeek ? "deepseek" : "kimi";
        if (_settingsData.ActiveTab == active)
        {
            return;
        }

        ExperimentSettings next = _settingsData with { ActiveTab = active };
        if (SettingsStore.Save(_stateDirectory, next))
        {
            _settingsData = next;
            DebugLog.Write($"ActiveTab saved = {active}");
        }
        else
        {
            DebugLog.Write("ActiveTab save failed");
        }
    }

    private void OpenSkills()
    {
        if (_exiting)
        {
            return;
        }

        _skillsOpen = true;
        _main.SetChildWindowOpen(_settingsOpen || _skillsOpen);
        _skills.ShowSkills();
        DebugLog.Write("Skills opened");
    }

    private void CloseSkills()
    {
        _skills.HideWindow();
        _skillsOpen = false;
        _main.SetChildWindowOpen(_settingsOpen || _skillsOpen);
        DebugLog.Write("Skills closed");
    }

    /// <summary>
    /// S4 WebView2 sign-in PoC: spawn the same exe as a short-lived
    /// --login-host process (InPrivate WebView2, no app IPC, no credential
    /// storage). One host at a time; a failed launch is log-only, never a dialog.
    /// </summary>
    private void OpenLoginHost()
    {
        if (_exiting)
        {
            return;
        }

        if (_loginHost is { HasExited: false })
        {
            DebugLog.Write("Login host already running");
            return;
        }

        try
        {
            _loginHost?.Dispose();
            string? exe = Environment.ProcessPath;
            if (string.IsNullOrEmpty(exe))
            {
                DebugLog.Write("Login host not started: no process path");
                return;
            }

            var info = new ProcessStartInfo
            {
                FileName = exe,
                Arguments = $"--login-host --parent-pid {Environment.ProcessId}",
                UseShellExecute = false,
            };
            _loginHost = Process.Start(info);
            DebugLog.Write("Login host started pid=" + (_loginHost?.Id.ToString() ?? "null"));
        }
        catch (Exception ex)
        {
            DebugLog.Write("Login host start failed: " + ex.GetType().Name + ": " + ex.Message);
        }
    }

    /// <summary>DEBUG harness only (--open menu): show the tray menu at the current cursor.</summary>
    private void OpenMenuDebug()
    {
        if (_exiting)
        {
            return;
        }

        if (NativeMethods.GetCursorPos(out NativeMethods.Point cursor))
        {
            _menu.ShowAtCursor(cursor);
            DebugLog.Write($"Menu debug opened at {cursor.X},{cursor.Y}");
        }
        else
        {
            DebugLog.Write("Menu debug: cursor unavailable");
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
            _settings.AllowClose();
            _skills.AllowClose();
            _main.Close();
            _menu.Close();
            _settings.Close();
            _skills.Close();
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
        _loginHost?.Dispose();
        _loginHost = null;
        _cts.Dispose();
    }
}
