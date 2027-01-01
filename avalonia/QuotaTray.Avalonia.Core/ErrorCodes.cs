namespace QuotaTray.Avalonia.Core;

/// <summary>
/// Wire error codes that the docked Tauri app and the Avalonia view models
/// match on. The Kimi values come from <c>quota.rs</c> / <c>main.ts</c>
/// (<c>no-token</c> is configuration, <c>token-expired</c> is a failure); the
/// DeepSeek values come from <c>deepseek/mod.rs</c> and <c>client.rs</c>.
/// </summary>
public static class ErrorCodes
{
    /// <summary>Kimi: no Kimi credential is configured (configuration state, never a failure).</summary>
    public const string NoToken = "no-token";

    /// <summary>Kimi: the stored CLI token expired; DeepSeek usage: the console token was refused.</summary>
    public const string TokenExpired = "token-expired";

    /// <summary>DeepSeek: no API key (balance half not configured).</summary>
    public const string NoApiKey = "no-api-key";

    /// <summary>DeepSeek: no console user token (usage half not configured).</summary>
    public const string NoUserToken = "no-user-token";

    /// <summary>DeepSeek balance: the API key was refused (HTTP 401).</summary>
    public const string KeyInvalid = "key-invalid";

    public const string RateLimited = "rate-limited";
    public const string ServerError = "server-error";
    public const string NetworkError = "network-error";
    public const string ParseError = "parse-error";

    // Kimi's fetch layer keeps the .NET exception names of the WPF reference so
    // --test-fetch output stays comparable with it.
    public const string HttpRequestException = "HttpRequestException";
    public const string TaskCanceledException = "TaskCanceledException";
    public const string JsonException = "JsonException";

    /// <summary>DeepSeek HTTP failures other than the named cases: <c>http-N</c>.</summary>
    public static string Http(int statusCode) => "http-" + statusCode.ToString(System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>
/// Failure codes produced by the probe layer itself (not by the provider).
/// They are ordinary real failures for <see cref="QuotaResult.IsFailure"/> and
/// <see cref="DeepseekResult.IsFailure"/>, so the header and the tray tooltip
/// paint the standard failure state while last-good values stay on screen.
/// </summary>
public static class ProbeFailures
{
    public const string NotConfigured = "probe-not-configured";
    public const string ExecutableNotFound = "probe-not-found";
    public const string StartFailed = "probe-start-failed";
    public const string TimedOut = "probe-timeout";
    public const string Canceled = "probe-canceled";
    public const string NonZeroExit = "probe-exit-error";
    public const string InvalidJson = "probe-invalid-json";
    public const string Failed = "probe-failed";

    /// <summary>Maps a probe status to the failure code used as the domain error string.</summary>
    public static string? FailureCode(ProbeStatus status) => status switch
    {
        ProbeStatus.Success => null,
        ProbeStatus.NotConfigured => NotConfigured,
        ProbeStatus.ExecutableNotFound => ExecutableNotFound,
        ProbeStatus.StartFailed => StartFailed,
        ProbeStatus.TimedOut => TimedOut,
        ProbeStatus.Canceled => Canceled,
        ProbeStatus.NonZeroExit => NonZeroExit,
        ProbeStatus.InvalidJson => InvalidJson,
        _ => Failed,
    };
}
