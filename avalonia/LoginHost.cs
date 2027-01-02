using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;
using QuotaTray.Avalonia.Core;
using QuotaTray.Avalonia.Platform;
using Timer = System.Windows.Forms.Timer;

namespace QuotaTray.Avalonia;

/// <summary>
/// S4 WebView2 sign-in PoC host. It runs as a short-lived child process
/// (`QuotaTray.Avalonia.exe --login-host [--probe --report path] [--parent-pid pid]`)
/// so it never fights the tray app's single-instance mutex or its WebView-free
/// shell:
///   - loads https://platform.deepseek.com/ in an InPrivate WebView2 controller
///     (its own isolated user-data folder, never the shipped app's profile);
///   - injects the same-origin Bearer hook from src-tauri/src/login.rs into every
///     document before navigation;
///   - cancels every quotatray://capture navigation and only acts on a message
///     carrying this window's nonce;
///   - registers NO host objects and NO web-message handler, so the remote page
///     has no app IPC surface (the report channel is the cancelled navigation);
///   - never stores, verifies or logs a captured token: it is a proof of the
///     channel, not a credential integration.
/// `--probe` fires the hook's own sender and one same-origin fetch with a fake
/// Bearer, exercises a forged-nonce navigation, writes a JSON report and exits
/// 0 only when the whole channel proved itself.
/// </summary>
public static class LoginHost
{
    public const string Title = "DeepSeek sign-in";
    public const string WebView2DirEnvironmentVariable = "QUOTA_TRAY_AVALONIA_WEBVIEW2_DIR";
    private static readonly TimeSpan PageTimeout = TimeSpan.FromSeconds(240);
    private static readonly TimeSpan ProbeAnswerTimeout = TimeSpan.FromSeconds(15);

    public static int Run(string[] args)
    {
        HostOptions options;
        try
        {
            options = HostOptions.Parse(args);
        }
        catch (ArgumentException ex)
        {
            Console.Error.WriteLine("login-host: " + ex.Message);
            return 2;
        }

        try
        {
            System.Windows.Forms.Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            System.Windows.Forms.Application.EnableVisualStyles();
            using var form = new Form
            {
                Text = Title,
                ClientSize = new Size(900, 680),
                MinimumSize = new Size(640, 480),
                StartPosition = FormStartPosition.CenterScreen,
                TopMost = true,
                BackColor = Color.FromArgb(0x18, 0x18, 0x17),
                AutoScaleMode = AutoScaleMode.None,
            };
            using var session = new HostSession(form, options);
            form.Shown += async (_, _) => await session.StartAsync();
            form.Resize += (_, _) => session.UpdateBounds();
            form.FormClosed += (_, _) => session.DisposeController();
            System.Windows.Forms.Application.Run(form);
            return session.ExitCode;
        }
        catch (Exception ex)
        {
            string error = ex.GetType().Name + ": " + ex.Message;
            DebugLog.Write("login-host: fatal " + error);
            TryWriteReport(options.ReportPath, new Dictionary<string, object?>
            {
                ["verdict"] = "FAIL",
                ["mode"] = options.Probe ? "probe" : "interactive",
                ["error"] = "host-crash: " + error,
            });
            Console.Error.WriteLine("login-host: " + error);
            return 2;
        }
    }

    /// <summary>
    /// The PoC's own WebView2 user-data folder: QUOTA_TRAY_AVALONIA_WEBVIEW2_DIR
    /// when set, else %LOCALAPPDATA%\QuotaTray-Avalonia\WebView2. Deliberately
    /// never %LOCALAPPDATA%\com.shawnqi.quotatray (the shipped app's profile).
    /// </summary>
    public static string ResolveUserDataDirectory()
    {
        string? overridden = Environment.GetEnvironmentVariable(WebView2DirEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(overridden))
        {
            return overridden.Trim();
        }

        string? local = Environment.GetEnvironmentVariable("LOCALAPPDATA");
        string root = !string.IsNullOrWhiteSpace(local)
            ? Path.Combine(local, "QuotaTray-Avalonia")
            : Path.Combine(Path.GetTempPath(), "QuotaTray-Avalonia");
        return Path.Combine(root, "WebView2");
    }

    private static string NewNonce()
    {
        return Environment.ProcessId.ToString("x") + "-" + Guid.NewGuid().ToString("N");
    }

    private static bool ParentAlive(int pid)
    {
        try
        {
            using Process process = Process.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            // The pid no longer names a process: the parent is gone.
            return false;
        }
        catch (Exception)
        {
            // Access denied or another unknown answer: never kill a live sign-in.
            return true;
        }
    }

    private static void TryWriteReport(string? path, Dictionary<string, object?> report)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            return;
        }

        try
        {
            string full = Path.GetFullPath(path);
            string? directory = Path.GetDirectoryName(full);
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(full, JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            DebugLog.Write("login-host: report write failed: " + ex.GetType().Name);
        }
    }

    private sealed record HostOptions(bool Probe, string? ReportPath, int? ParentPid)
    {
        public static HostOptions Parse(string[] args)
        {
            bool probe = false;
            string? report = null;
            int? parent = null;
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i])
                {
                    case "--login-host":
                        break;
                    case "--probe":
                        probe = true;
                        break;
                    case "--report":
                        if (i + 1 >= args.Length || string.IsNullOrWhiteSpace(args[i + 1]))
                        {
                            throw new ArgumentException("--report needs a file path");
                        }

                        report = Path.GetFullPath(args[++i]);
                        break;
                    case "--parent-pid":
                        if (i + 1 >= args.Length
                            || !int.TryParse(args[++i], out int pid)
                            || pid <= 0)
                        {
                            throw new ArgumentException("Invalid --parent-pid");
                        }

                        parent = pid;
                        break;
                    default:
                        throw new ArgumentException($"Unknown login-host argument '{args[i]}'");
                }
            }

            return new HostOptions(probe, report, parent);
        }
    }

    private sealed class HostSession : IDisposable
    {
        private readonly Form _form;
        private readonly HostOptions _options;
        private readonly Stopwatch _clock = Stopwatch.StartNew();
        private readonly string _nonce = NewNonce();
        private CoreWebView2Controller? _controller;
        private CoreWebView2? _core;
        private Timer? _parentTimer;
        private bool _probeStarted;
        private bool _probeFinished;
        private bool _pageCompleted;
        private bool _navSuccess;
        private int _httpStatus;
        private bool _inPrivate;
        private bool _hookInjected;
        private int _hostObjects = -1;
        private bool _hasWebviewBridge;
        private string? _pageOrigin;
        private bool _probeKindReceived;
        private bool _probeTokenReceived;
        private int _probeCandidateLength;
        private int _otherCandidates;
        private int _droppedNoNonce;
        private int _captureNavigations;
        private int _unknownKinds;
        private bool _usageRequestSeen;
        private string _usageAppVersion = string.Empty;
        private string? _error;

        public HostSession(Form form, HostOptions options)
        {
            _form = form;
            _options = options;
        }

        public int ExitCode { get; private set; }

        public async Task StartAsync()
        {
            ApplyDpiSize();
            StartParentWatch();
            try
            {
                string userDataDirectory = ResolveUserDataDirectory();
                Directory.CreateDirectory(userDataDirectory);
                DebugLog.Write($"login-host: start probe={_options.Probe} dataDir={userDataDirectory}");

                CoreWebView2Environment environment = await CoreWebView2Environment.CreateAsync(
                    browserExecutableFolder: null,
                    userDataFolder: userDataDirectory,
                    options: null);
                CoreWebView2ControllerOptions controllerOptions = environment.CreateCoreWebView2ControllerOptions();
                controllerOptions.IsInPrivateModeEnabled = true;
                _controller = await environment.CreateCoreWebView2ControllerAsync(_form.Handle, controllerOptions);
                UpdateBounds();
                _core = _controller.CoreWebView2;
                _inPrivate = _core.Profile.IsInPrivateModeEnabled;
                _core.NavigationStarting += OnNavigationStarting;
                _core.NavigationCompleted += OnNavigationCompleted;
                // Keep the PoC in one window: a popup is never given an app surface.
                _core.NewWindowRequested += (_, e) => e.Handled = true;

                string hook = LoginHook.HookJs.Replace(LoginCapture.NoncePlaceholder, _nonce);
                await _core.AddScriptToExecuteOnDocumentCreatedAsync(hook);
                _core.Navigate(LoginCapture.ConsoleUrl);
                DebugLog.Write($"login-host: webview2 ready inPrivate={_inPrivate}");
                _ = WatchdogAsync();
            }
            catch (Exception ex)
            {
                _error = "webview2-init: " + ex.GetType().Name + ": " + ex.Message;
                DebugLog.Write("login-host: " + _error);
                Finish(close: _options.Probe);
                if (!_options.Probe)
                {
                    _form.BeginInvoke(new Action(() =>
                    {
                        if (!_form.IsDisposed)
                        {
                            _form.Close();
                        }
                    }));
                }
            }
        }

        public void UpdateBounds()
        {
            if (_controller is null)
            {
                return;
            }

            try
            {
                _controller.Bounds = _form.ClientRectangle;
            }
            catch (Exception)
            {
                // A controller torn down mid-resize is not an error worth surfacing.
            }
        }

        /// <summary>
        /// Tauri sizes the sign-in window at 900x680 DIP with a 640x480 minimum.
        /// A code-only WinForms Form does not auto-scale from a designer baseline,
        /// so compute the client size in physical pixels from this window's DPI
        /// and centre the outer rectangle on the primary work area once.
        /// </summary>
        private void ApplyDpiSize()
        {
            double scale = 1.0;
            if (NativeMethods.TryGetWindowDpi(_form.Handle, out uint dpi) && dpi > 0)
            {
                scale = dpi / 96.0;
            }

            int nonClientWidth = Math.Max(0, _form.Width - _form.ClientSize.Width);
            int nonClientHeight = Math.Max(0, _form.Height - _form.ClientSize.Height);
            _form.MinimumSize = new Size(
                (int)Math.Round(640 * scale) + nonClientWidth,
                (int)Math.Round(480 * scale) + nonClientHeight);
            _form.ClientSize = new Size(
                (int)Math.Round(900 * scale),
                (int)Math.Round(680 * scale));
            Rectangle area = Screen.PrimaryScreen?.WorkingArea ?? Screen.GetWorkingArea(_form);
            _form.Location = new Point(
                area.Left + (area.Width - _form.Width) / 2,
                area.Top + (area.Height - _form.Height) / 2);
            DebugLog.Write($"login-host: window dpi={dpi} scale={scale:F2} client={_form.ClientSize.Width}x{_form.ClientSize.Height}");
        }

        public void DisposeController()
        {
            _parentTimer?.Stop();
            _parentTimer?.Dispose();
            _parentTimer = null;
            try
            {
                _controller?.Close();
            }
            catch (Exception)
            {
                // Best effort teardown; the process is exiting anyway.
            }

            _controller = null;
            _core = null;
        }

        public void Dispose()
        {
            DisposeController();
        }

        private void StartParentWatch()
        {
            if (_options.ParentPid is not { } pid)
            {
                return;
            }

            _parentTimer = new Timer { Interval = 1000 };
            _parentTimer.Tick += (_, _) =>
            {
                if (ParentAlive(pid))
                {
                    return;
                }

                _parentTimer?.Stop();
                ExitCode = 3;
                DebugLog.Write("login-host: parent exited, closing");
                if (!_form.IsDisposed)
                {
                    _form.Close();
                }
            };
            _parentTimer.Start();
        }

        private async Task WatchdogAsync()
        {
            if (!_options.Probe)
            {
                return;
            }

            try
            {
                DateTime deadline = DateTime.UtcNow + PageTimeout;
                while (!_probeStarted && DateTime.UtcNow < deadline && !_form.IsDisposed)
                {
                    await Task.Delay(250);
                }

                if (!_probeStarted)
                {
                    _error ??= "page-timeout";
                    Finish(close: true);
                }
            }
            catch (Exception)
            {
                // The form went away while waiting; nothing left to report to.
            }
        }

        private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
        {
            string? uri = e.Uri;
            if (!LoginCapture.IsCaptureScheme(uri))
            {
                return;
            }

            e.Cancel = true;
            _captureNavigations++;
            if (!LoginCapture.TryParseCaptureUri(uri, out CaptureMessage? message) || message is null)
            {
                _unknownKinds++;
                return;
            }

            if (!LoginCapture.HasExpectedNonce(message, _nonce))
            {
                _droppedNoNonce++;
                DebugLog.Write("login-host: capture without the session nonce, dropped");
                return;
            }

            switch (message.Kind)
            {
                case "probe":
                    _probeKindReceived = true;
                    DebugLog.Write("login-host: probe capture received");
                    break;
                case "token":
                    if (!LoginCapture.IsCandidateToken(message))
                    {
                        break;
                    }

                    if (message.Token == LoginCapture.ProbeToken)
                    {
                        _probeTokenReceived = true;
                        _probeCandidateLength = message.Token.Length;
                        DebugLog.Write("login-host: probe fetch capture received");
                    }
                    else
                    {
                        // PoC only: record the shape, never the value, never save it.
                        _otherCandidates++;
                        DebugLog.Write($"login-host: candidate captured len={message.Token.Length} (PoC: not saved)");
                    }

                    break;
                case "request":
                    if (!message.RequestUrl.Contains("quotatray=probe", StringComparison.Ordinal))
                    {
                        _usageRequestSeen = true;
                        _usageAppVersion = Sanitize(message.AppVersion);
                    }

                    break;
                default:
                    _unknownKinds++;
                    break;
            }
        }

        private static string Sanitize(string value)
        {
            var builder = new System.Text.StringBuilder();
            foreach (char ch in value)
            {
                if (char.IsAsciiLetterOrDigit(ch) || ch is '.' or '-' or '_' or '+')
                {
                    builder.Append(ch);
                }

                if (builder.Length >= 40)
                {
                    break;
                }
            }

            return builder.ToString();
        }

        private void OnNavigationCompleted(object? sender, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (_core is null || _probeStarted || _probeFinished)
            {
                return;
            }

            string source = _core.Source ?? string.Empty;
            if (!source.StartsWith(LoginCapture.ConsoleOrigin, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _pageCompleted = true;
            _navSuccess = e.IsSuccess;
            _httpStatus = e.HttpStatusCode;
            DebugLog.Write($"login-host: page completed success={e.IsSuccess} status={e.HttpStatusCode}");
            if (_options.Probe)
            {
                _ = RunProbeAsync();
            }
        }

        private async Task RunProbeAsync()
        {
            if (_probeStarted || _core is null)
            {
                return;
            }

            _probeStarted = true;
            try
            {
                // Let the console's first scripts settle, then inspect the bridge
                // surface and fire the hook's own sender + one wrapped fetch.
                await Task.Delay(1200);
                string bridgeRaw = await _core.ExecuteScriptAsync(LoginHook.BridgeProbeScript);
                ParseBridgeProbe(bridgeRaw);
                await _core.ExecuteScriptAsync(LoginHook.ProbeScript);
                await _core.ExecuteScriptAsync(LoginHook.ForgedCaptureScript);

                DateTime deadline = DateTime.UtcNow + ProbeAnswerTimeout;
                while (DateTime.UtcNow < deadline)
                {
                    if (_probeKindReceived && _probeTokenReceived && _droppedNoNonce >= 1 && _usageRequestSeen)
                    {
                        break;
                    }

                    await Task.Delay(100);
                }

                if (!(_probeKindReceived && _probeTokenReceived && _droppedNoNonce >= 1 && _usageRequestSeen))
                {
                    _error ??= $"probe-timeout(kind={_probeKindReceived},token={_probeTokenReceived},forgedDropped={_droppedNoNonce},usage={_usageRequestSeen})";
                }

                Finish(close: true);
            }
            catch (Exception ex)
            {
                _error ??= "probe-run: " + ex.GetType().Name + ": " + ex.Message;
                Finish(close: true);
            }
        }

        private void ParseBridgeProbe(string raw)
        {
            try
            {
                string? inner = JsonSerializer.Deserialize<string>(raw);
                if (inner is null)
                {
                    return;
                }

                using JsonDocument document = JsonDocument.Parse(inner);
                JsonElement root = document.RootElement;
                if (root.TryGetProperty("hasWebview", out JsonElement hasWebview)
                    && hasWebview.ValueKind == JsonValueKind.True)
                {
                    _hasWebviewBridge = true;
                }

                if (root.TryGetProperty("hostObjects", out JsonElement hostObjects)
                    && hostObjects.ValueKind == JsonValueKind.Number)
                {
                    _hostObjects = hostObjects.GetInt32();
                }

                if (root.TryGetProperty("hook", out JsonElement hook)
                    && hook.ValueKind == JsonValueKind.True)
                {
                    _hookInjected = true;
                }

                if (root.TryGetProperty("origin", out JsonElement origin)
                    && origin.ValueKind == JsonValueKind.String)
                {
                    _pageOrigin = origin.GetString();
                }
            }
            catch (Exception ex)
            {
                DebugLog.Write("login-host: bridge probe unreadable: " + ex.GetType().Name);
            }
        }

        private void Finish(bool close)
        {
            if (_probeFinished)
            {
                return;
            }

            _probeFinished = true;
            bool pass = _error is null
                && _inPrivate
                && _hookInjected
                && _probeKindReceived
                && _probeTokenReceived
                && _droppedNoNonce >= 1
                && (!_options.Probe || _usageRequestSeen);
            if (_options.Probe)
            {
                ExitCode = pass ? 0 : 1;
            }

            var report = new Dictionary<string, object?>
            {
                ["verdict"] = _options.Probe ? (pass ? "PASS" : "FAIL") : "interactive",
                ["mode"] = _options.Probe ? "probe" : "interactive",
                ["consoleUrl"] = LoginCapture.ConsoleUrl,
                ["inPrivate"] = _inPrivate,
                ["pageOrigin"] = _pageOrigin,
                ["hookInjected"] = _hookInjected,
                ["navigationCompleted"] = _pageCompleted,
                ["navigationSuccess"] = _navSuccess,
                ["httpStatusCode"] = _httpStatus,
                ["probeCaptureReceived"] = _probeKindReceived,
                ["probeTokenCaptured"] = _probeTokenReceived,
                ["probeCandidateLength"] = _probeCandidateLength,
                ["otherCandidatesSeen"] = _otherCandidates,
                ["forgedNonceDropped"] = _droppedNoNonce,
                ["captureNavigations"] = _captureNavigations,
                ["hostObjectsCount"] = _hostObjects,
                ["hasWebViewBridge"] = _hasWebviewBridge,
                ["usageRequestShapeSeen"] = _usageRequestSeen,
                ["usageRequestAppVersion"] = _usageAppVersion,
                ["unknownCaptureKinds"] = _unknownKinds,
                ["elapsedMs"] = _clock.ElapsedMilliseconds,
                ["error"] = _error,
                ["tokenPersistenceImplemented"] = false,
                ["webMessageReceivedSubscribed"] = false,
                ["webResourceRequestedSubscribed"] = false,
                ["note"] = "PoC only: captured candidates are never stored, verified or logged. usageRequestShapeSeen/hostObjectsCount/hookInjected/forgedNonceDropped are runtime observations; tokenPersistenceImplemented, webMessageReceivedSubscribed and webResourceRequestedSubscribed are source-level invariants (no such code exists in LoginHost), not runtime measurements.",
            };
            TryWriteReport(_options.ReportPath, report);

            if (_options.Probe)
            {
                Console.WriteLine(
                    $"login-host: verdict={(pass ? "PASS" : "FAIL")} inprivate={(_inPrivate ? 1 : 0)} " +
                    $"hook={(_hookInjected ? 1 : 0)} sender={(_probeKindReceived ? "ok" : "missing")} " +
                    $"fetch={(_probeTokenReceived ? "ok" : "missing")} forgedDropped={_droppedNoNonce} " +
                    $"hostObjects={_hostObjects} error={_error ?? "none"}");
            }

            if (close && !_form.IsDisposed)
            {
                _form.BeginInvoke(new Action(() =>
                {
                    if (!_form.IsDisposed)
                    {
                        _form.Close();
                    }
                }));
            }
        }
    }
}
