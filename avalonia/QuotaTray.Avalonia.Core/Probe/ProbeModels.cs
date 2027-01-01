namespace QuotaTray.Avalonia.Core;

/// <summary>Which headless self-check of the existing Quota Tray exe to run.</summary>
public enum ProbeKind
{
    /// <summary>DeepSeek balance + usage: <c>--test-deepseek</c>.</summary>
    DeepSeek,

    /// <summary>Kimi quota: <c>--test-fetch</c>.</summary>
    Kimi,
}

/// <summary>Probe constants: the CLI flags and the default per-provider budgets.</summary>
public static class ProbeKinds
{
    /// <summary>The headless flag the probe process is started with.</summary>
    public static string Argument(ProbeKind kind) => kind switch
    {
        ProbeKind.Kimi => "--test-fetch",
        ProbeKind.DeepSeek => "--test-deepseek",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>
    /// Default wall-clock budget. Kimi's fetch is one HTTP request (10 s client
    /// timeout); a DeepSeek fetch can walk candidate usage bases, the balance,
    /// the month pair and the range pair plus /models, and the backend's worst
    /// case is ~90 s (PLAN §5.3), so it gets 120 s. Override with
    /// <see cref="ProbeOptions.Timeout"/>.
    /// </summary>
    public static TimeSpan DefaultTimeout(ProbeKind kind) => kind switch
    {
        ProbeKind.Kimi => TimeSpan.FromSeconds(30),
        ProbeKind.DeepSeek => TimeSpan.FromSeconds(120),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}

/// <summary>Outcome classification of one probe invocation.</summary>
public enum ProbeStatus
{
    /// <summary>Exit code 0 and stdout parsed as the expected payload (provider-level errors included).</summary>
    Success,

    /// <summary>No explicit path and QUOTA_TRAY_PROBE_EXE is unset or blank.</summary>
    NotConfigured,

    /// <summary>The resolved executable path does not exist.</summary>
    ExecutableNotFound,

    /// <summary>The process could not be started (access denied, invalid image, ...).</summary>
    StartFailed,

    /// <summary>The process exceeded its budget and was killed; classified as a failure.</summary>
    TimedOut,

    /// <summary>The caller's cancellation token fired; the process was killed.</summary>
    Canceled,

    /// <summary>The process exited with a non-zero exit code; classified as a failure.</summary>
    NonZeroExit,

    /// <summary>Exit code 0 but stdout was not valid JSON of the expected shape; classified as a failure.</summary>
    InvalidJson,
}

/// <summary>One process invocation a runner is asked to perform.</summary>
public sealed record ProbeInvocation
{
    /// <summary>Absolute or relative path of the executable to start (never a shell command line).</summary>
    public required string ExecutablePath { get; init; }

    /// <summary>Arguments passed verbatim (no shell involved); the probe uses <c>--test-fetch</c> / <c>--test-deepseek</c>.</summary>
    public IReadOnlyList<string> Arguments { get; init; } = Array.Empty<string>();

    /// <summary>Wall-clock budget after which the runner kills the process tree.</summary>
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);
}

/// <summary>
/// Raw outcome of running one process. <see cref="Stdout"/> is the only text
/// channel the client parses; stderr is never carried, only
/// <see cref="HadStderr"/> (a diagnostic signal: bytes appeared on stderr, the
/// content is discarded and never logged or shown).
/// </summary>
public sealed record ProbeProcessResult
{
    /// <summary>False when the process could not be started at all (see <see cref="StartError"/>).</summary>
    public bool Started { get; init; } = true;

    /// <summary>Exit code when the process ran to completion; null on timeout/cancel/start failure.</summary>
    public int? ExitCode { get; init; }

    /// <summary>Captured stdout (complete when <see cref="TimedOut"/> and <see cref="Canceled"/> are false).</summary>
    public string Stdout { get; init; } = string.Empty;

    public bool TimedOut { get; init; }
    public bool Canceled { get; init; }

    /// <summary>True when the process wrote anything to stderr. The text itself is discarded.</summary>
    public bool HadStderr { get; init; }

    /// <summary>Short machine category for a start failure (<c>file-not-found</c>, <c>access-denied</c>, <c>start-failed</c>); never raw text.</summary>
    public string? StartError { get; init; }
}

/// <summary>
/// Classified probe result. <see cref="Value"/> is present only on
/// <see cref="ProbeStatus.Success"/>. A success whose payload carries a
/// provider error (for example <see cref="QuotaResult.Error"/> = <c>no-token</c>)
/// is still a success here: provider errors are data, not probe failures.
/// </summary>
public sealed record ProbeOutcome<T> where T : class
{
    public ProbeStatus Status { get; init; }
    public T? Value { get; init; }
    public int? ExitCode { get; init; }
    public bool HadStderr { get; init; }

    public bool IsSuccess => Status == ProbeStatus.Success && Value is not null;

    /// <summary>The domain failure code for a non-success outcome (see <see cref="ProbeFailures"/>).</summary>
    public string? FailureCode => IsSuccess ? null : ProbeFailures.FailureCode(Status) ?? ProbeFailures.Failed;
}

/// <summary>Client configuration. Explicit values override the environment.</summary>
public sealed record ProbeOptions
{
    /// <summary>
    /// Explicit probe exe path. When null/blank, <c>QUOTA_TRAY_PROBE_EXE</c> is
    /// read from the environment. There is no compiled-in or hard-coded path.
    /// </summary>
    public string? ExecutablePath { get; init; }

    /// <summary>
    /// Wall-clock budget for every probe. When null (or non-positive) the
    /// per-provider default from <see cref="ProbeKinds.DefaultTimeout"/> is used.
    /// </summary>
    public TimeSpan? Timeout { get; init; }
}

/// <summary>Parser delegate used by the probe client to decode stdout.</summary>
public delegate bool ProbePayloadParser<T>(string? json, out T? value) where T : class;

/// <summary>
/// Injectable process runner. The default is <see cref="ProcessProbeRunner"/>;
/// tests substitute a fake. Implementations must honour
/// <see cref="ProbeInvocation.Timeout"/> and the cancellation token by killing
/// the child and returning a <see cref="ProbeProcessResult"/> with the
/// corresponding flag rather than throwing.
/// </summary>
public interface IProbeRunner
{
    Task<ProbeProcessResult> RunAsync(ProbeInvocation invocation, CancellationToken cancellationToken = default);
}
