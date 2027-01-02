using System;
using System.Collections.Generic;

namespace QuotaTray.Avalonia.Core;

/// <summary>Query values carried by a cancelled quotatray://capture navigation.</summary>
public sealed record CaptureMessage(
    string Nonce,
    string Kind,
    string Token,
    string RequestUrl,
    string AppVersion);

/// <summary>
/// Pure side of the DeepSeek sign-in capture channel (PLAN §5.2 / S4 PoC).
/// The remote page gets no app IPC: the injected hook reports through a
/// navigation to a private scheme, the host cancels every such navigation and
/// only acts on a message carrying this window's nonce. Ported from
/// src-tauri/src/login.rs::on_navigation.
/// </summary>
public static class LoginCapture
{
    public const string Scheme = "quotatray";
    public const string CaptureHost = "capture";
    public const string ConsoleOrigin = "https://platform.deepseek.com";
    public const string ConsoleUrl = "https://platform.deepseek.com/";
    public const string NoncePlaceholder = "__QUOTATRAY_NONCE__";
    public const string ProbeToken = "probe-token-that-is-long-enough-000";
    public const int MinimumTokenLength = 20;

    public static bool IsCaptureScheme(string? uri) =>
        uri is not null && uri.StartsWith(Scheme + ":", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Parse a capture navigation. Returns false for any URI that is not the
    /// quotatray://capture report shape; query keys are decoded the way the
    /// Rust host's url::Url::query_pairs() did (+ is a space, percent escapes
    /// are decoded). Unknown keys are ignored.
    /// </summary>
    public static bool TryParseCaptureUri(string? uri, out CaptureMessage? message)
    {
        message = null;
        if (!IsCaptureScheme(uri))
        {
            return false;
        }

        Uri parsed;
        try
        {
            if (!Uri.TryCreate(uri, UriKind.Absolute, out parsed!))
            {
                return false;
            }
        }
        catch (Exception)
        {
            return false;
        }

        if (!string.Equals(parsed.Scheme, Scheme, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.Equals(parsed.Host, CaptureHost, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        string query = parsed.Query;
        if (query.StartsWith('?'))
        {
            query = query[1..];
        }

        foreach (string pair in query.Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            int equals = pair.IndexOf('=');
            string key = equals >= 0 ? pair[..equals] : pair;
            string value = equals >= 0 ? pair[(equals + 1)..] : string.Empty;
            values[Decode(key)] = Decode(value);
        }

        message = new CaptureMessage(
            values.GetValueOrDefault("nonce") ?? string.Empty,
            values.GetValueOrDefault("kind") ?? string.Empty,
            values.GetValueOrDefault("token") ?? string.Empty,
            values.GetValueOrDefault("url") ?? string.Empty,
            values.GetValueOrDefault("appVersion") ?? string.Empty);
        return true;
    }

    /// <summary>
    /// Only the injected hook's sender knows the per-window nonce; a frame or a
    /// page script navigating to the scheme on its own cannot forge it.
    /// </summary>
    public static bool HasExpectedNonce(CaptureMessage message, string expectedNonce) =>
        string.Equals(message.Nonce, expectedNonce, StringComparison.Ordinal);

    /// <summary>A token candidate is worth acting on only at 20+ characters.</summary>
    public static bool IsCandidateToken(CaptureMessage message) =>
        message.Kind == "token" && message.Token.Length >= MinimumTokenLength;

    private static string Decode(string value)
    {
        try
        {
            return Uri.UnescapeDataString(value.Replace('+', ' '));
        }
        catch (Exception)
        {
            return value;
        }
    }
}
