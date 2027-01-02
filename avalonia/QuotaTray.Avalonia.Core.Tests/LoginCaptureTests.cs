using QuotaTray.Avalonia.Core;
using Xunit;

namespace QuotaTray.Avalonia.Core.Tests;

/// <summary>
/// The cancelled-navigation capture URI parser (S4 WebView2 sign-in PoC).
/// Mirrors the query contract of src-tauri/src/login.rs::on_navigation.
/// </summary>
public class LoginCaptureTests
{
    [Fact]
    public void A_probe_navigation_parses_nonce_and_kind()
    {
        bool parsed = LoginCapture.TryParseCaptureUri(
            "quotatray://capture?nonce=abc123&kind=probe",
            out CaptureMessage? message);

        Assert.True(parsed);
        Assert.NotNull(message);
        Assert.Equal("abc123", message!.Nonce);
        Assert.Equal("probe", message.Kind);
        Assert.Equal(string.Empty, message.Token);
    }

    [Fact]
    public void A_token_navigation_decodes_percent_escapes()
    {
        // encodeURIComponent leaves '-' and '_' alone and encodes '=' and '/'.
        bool parsed = LoginCapture.TryParseCaptureUri(
            "quotatray://capture/?nonce=n1&kind=token&token=probe-token%2Dwith%2Fslash%3D",
            out CaptureMessage? message);

        Assert.True(parsed);
        Assert.Equal("token", message!.Kind);
        Assert.Equal("probe-token-with/slash=", message.Token);
        Assert.Equal("n1", message.Nonce);
    }

    [Fact]
    public void Usage_request_shape_and_app_version_are_decoded()
    {
        string encoded = Uri.EscapeDataString(
            "https://platform.deepseek.com/api/v0/usage/amount?month=1&year=2000&x=1");
        bool parsed = LoginCapture.TryParseCaptureUri(
            "quotatray://capture?nonce=n2&kind=request&url=" + encoded + "&appVersion=1.2.3",
            out CaptureMessage? message);

        Assert.True(parsed);
        Assert.Equal("request", message!.Kind);
        Assert.Equal("https://platform.deepseek.com/api/v0/usage/amount?month=1&year=2000&x=1", message.RequestUrl);
        Assert.Equal("1.2.3", message.AppVersion);
    }

    [Fact]
    public void A_plus_in_a_query_value_is_a_space_like_form_decoding()
    {
        Assert.True(LoginCapture.TryParseCaptureUri(
            "quotatray://capture?nonce=n&kind=request&url=a+b&appVersion=1+2",
            out CaptureMessage? message));
        Assert.Equal("a b", message!.RequestUrl);
        Assert.Equal("1 2", message.AppVersion);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("https://platform.deepseek.com/")]
    [InlineData("quotatray://other?nonce=n&kind=probe")]
    [InlineData("quotatrayx://capture?nonce=n&kind=probe")]
    public void Non_capture_uris_are_not_parsed(string? uri)
    {
        Assert.False(LoginCapture.TryParseCaptureUri(uri, out CaptureMessage? message));
        Assert.Null(message);
    }

    [Fact]
    public void Only_the_capture_scheme_is_recognised_for_cancellation()
    {
        Assert.True(LoginCapture.IsCaptureScheme("quotatray://capture?x=1"));
        Assert.True(LoginCapture.IsCaptureScheme("QuotaTray://capture"));
        Assert.False(LoginCapture.IsCaptureScheme("https://quotatray.example/"));
        Assert.False(LoginCapture.IsCaptureScheme(null));
    }

    [Fact]
    public void The_nonce_is_compared_exactly_and_tokens_need_20_chars()
    {
        Assert.True(LoginCapture.TryParseCaptureUri(
            "quotatray://capture?nonce=AbC&kind=token&token=12345678901234567890",
            out CaptureMessage? good));
        Assert.True(LoginCapture.HasExpectedNonce(good!, "AbC"));
        Assert.False(LoginCapture.HasExpectedNonce(good!, "abc"));
        Assert.True(LoginCapture.IsCandidateToken(good!));

        Assert.True(LoginCapture.TryParseCaptureUri(
            "quotatray://capture?nonce=x&kind=token&token=short",
            out CaptureMessage? shortToken));
        Assert.False(LoginCapture.IsCandidateToken(shortToken!));

        Assert.True(LoginCapture.TryParseCaptureUri(
            "quotatray://capture?nonce=x&kind=request&token=12345678901234567890",
            out CaptureMessage? request));
        Assert.False(LoginCapture.IsCandidateToken(request!));
    }
}
