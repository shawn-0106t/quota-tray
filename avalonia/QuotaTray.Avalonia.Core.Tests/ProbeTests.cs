using System.Diagnostics;
using System.Text;
using System.Text.Json;
using QuotaTray.Avalonia.Core;
using Xunit;

namespace QuotaTray.Avalonia.Core.Tests;

/// <summary>
/// Probe client classification with a fake runner, plus real process execution
/// of <see cref="ProcessProbeRunner"/> through harmless OS scripts (cmd.exe on
/// Windows, /bin/sh elsewhere): success, non-zero exit, bad JSON, stderr
/// discard, timeout and cancellation. No bash, no network, no real Quota Tray
/// credentials and no checked-in probe output.
/// </summary>
public class ProbeTests
{
    private const string KimiOkJson = """{"windows":[],"extra":null,"fetchedAt":"2026-01-01T00:00:00+08:00","error":null}""";
    private const string DeepSeekOkJson = """{"balance":null,"usage":null,"balanceError":"no-api-key","usageError":"no-user-token","fetchedAt":"2026-01-01T00:00:00+08:00"}""";

    // ---- fake runner plumbing -------------------------------------------------

    private sealed class FakeProbeRunner : IProbeRunner
    {
        public int Calls { get; private set; }
        public ProbeInvocation? LastInvocation { get; private set; }
        public Func<ProbeInvocation, CancellationToken, ProbeProcessResult> Handler { get; set; } = (_, _) => new ProbeProcessResult();

        public Task<ProbeProcessResult> RunAsync(ProbeInvocation invocation, CancellationToken cancellationToken = default)
        {
            Calls++;
            LastInvocation = invocation;
            return Task.FromResult(Handler(invocation, cancellationToken));
        }
    }

    private sealed class ThrowingRunner(Exception exception) : IProbeRunner
    {
        public int Calls { get; private set; }

        public Task<ProbeProcessResult> RunAsync(ProbeInvocation invocation, CancellationToken cancellationToken = default)
        {
            Calls++;
            return Task.FromException<ProbeProcessResult>(exception);
        }
    }

    private sealed class TempFile : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qt-probe-" + Guid.NewGuid().ToString("N") + ".exe");

        public TempFile() => File.WriteAllText(Path, string.Empty);

        public void Dispose()
        {
            try
            {
                File.Delete(Path);
            }
            catch (IOException)
            {
                // best-effort cleanup of a temp file
            }
        }
    }

    private static ProbeClient Client(FakeProbeRunner runner, string exePath, TimeSpan? timeout = null) =>
        new(runner, new ProbeOptions { ExecutablePath = exePath, Timeout = timeout });

    // ---- path resolution and invocation --------------------------------------

    [Fact]
    public async Task Explicit_path_overrides_the_environment_and_kimi_uses_test_fetch_with_a_30s_default_budget()
    {
        using TempFile explicitExe = new();
        using TempFile envExe = new();
        FakeProbeRunner runner = new()
        {
            Handler = (_, _) => new ProbeProcessResult { ExitCode = 0, Stdout = KimiOkJson },
        };
        ProbeClient client = new(
            runner,
            new ProbeOptions { ExecutablePath = explicitExe.Path },
            name => name == ProbeLocator.EnvironmentVariable ? envExe.Path : null);

        ProbeOutcome<QuotaResult> outcome = await client.FetchKimiAsync();

        Assert.Equal(ProbeStatus.Success, outcome.Status);
        Assert.True(outcome.IsSuccess);
        Assert.Null(outcome.FailureCode);
        Assert.NotNull(outcome.Value);
        Assert.Equal(0, outcome.ExitCode);
        Assert.False(outcome.HadStderr);
        Assert.Equal(1, runner.Calls);
        Assert.Equal(explicitExe.Path, runner.LastInvocation!.ExecutablePath);
        Assert.Equal(["--test-fetch"], runner.LastInvocation.Arguments);
        Assert.Equal(TimeSpan.FromSeconds(30), runner.LastInvocation.Timeout);
        Assert.Equal(explicitExe.Path, client.ResolveExecutablePath());
    }

    [Fact]
    public async Task Environment_path_is_used_when_no_explicit_path_and_deepseek_uses_test_deepseek_with_a_120s_default_budget()
    {
        using TempFile envExe = new();
        FakeProbeRunner runner = new()
        {
            Handler = (_, _) => new ProbeProcessResult { ExitCode = 0, Stdout = DeepSeekOkJson },
        };
        Func<string, string?> environment = name =>
            name == ProbeLocator.EnvironmentVariable ? "  " + envExe.Path + "  " : null;
        ProbeClient client = new(runner, options: null, getEnvironmentVariable: environment);

        ProbeOutcome<DeepseekResult> outcome = await client.FetchDeepSeekAsync();

        Assert.Equal(ProbeStatus.Success, outcome.Status);
        Assert.NotNull(outcome.Value);
        Assert.Equal(1, runner.Calls);
        Assert.Equal(envExe.Path, runner.LastInvocation!.ExecutablePath);
        Assert.Equal(["--test-deepseek"], runner.LastInvocation.Arguments);
        Assert.Equal(TimeSpan.FromSeconds(120), runner.LastInvocation.Timeout);
        // The config state in the payload is a valid probe result, not a probe failure.
        Assert.Equal("no-api-key", outcome.Value!.BalanceError);
        Assert.False(outcome.Value.IsFailure);
    }

    [Fact]
    public async Task Explicit_timeout_and_explicit_path_blank_fallbacks_are_normalized()
    {
        using TempFile exe = new();
        FakeProbeRunner runner = new()
        {
            Handler = (_, _) => new ProbeProcessResult { ExitCode = 0, Stdout = KimiOkJson },
        };
        // A blank explicit path falls back to the environment variable.
        ProbeClient client = new(
            runner,
            new ProbeOptions { ExecutablePath = "   ", Timeout = TimeSpan.FromSeconds(5) },
            name => name == ProbeLocator.EnvironmentVariable ? exe.Path : null);

        await client.FetchKimiAsync();
        Assert.Equal(TimeSpan.FromSeconds(5), runner.LastInvocation!.Timeout);

        // A non-positive timeout falls back to the per-provider default.
        ProbeClient nonPositive = new(runner, new ProbeOptions { ExecutablePath = exe.Path, Timeout = TimeSpan.Zero });
        await nonPositive.FetchKimiAsync();
        Assert.Equal(TimeSpan.FromSeconds(30), runner.LastInvocation!.Timeout);

        Assert.Equal(exe.Path, ProbeLocator.Resolve("  " + exe.Path + " ", _ => "ignored"));
        Assert.Null(ProbeLocator.Resolve(null, _ => null));
        Assert.Null(ProbeLocator.Resolve(null, _ => "   "));
        Assert.Equal("from-env", ProbeLocator.Resolve("", name => name == ProbeLocator.EnvironmentVariable ? "from-env" : null));
        Assert.Equal("explicit", ProbeLocator.Resolve("explicit", _ => "from-env"));
    }

    [Fact]
    public async Task Missing_or_blank_configuration_reports_NotConfigured_without_starting_a_process()
    {
        FakeProbeRunner runner = new();
        foreach (Func<string, string?> environment in new Func<string, string?>[] { _ => null, _ => "   " })
        {
            ProbeClient client = new(runner, options: null, getEnvironmentVariable: environment);
            ProbeOutcome<QuotaResult> outcome = await client.FetchKimiAsync();
            Assert.Equal(ProbeStatus.NotConfigured, outcome.Status);
            Assert.False(outcome.IsSuccess);
            Assert.Null(outcome.Value);
            Assert.Equal(ProbeFailures.NotConfigured, outcome.FailureCode);
            Assert.Null(outcome.ExitCode);
        }

        Assert.Equal(0, runner.Calls);
        ProbeClient client2 = new(runner, options: null, getEnvironmentVariable: _ => null);
        Assert.Equal(ProbeStatus.NotConfigured, (await client2.FetchDeepSeekAsync()).Status);
        Assert.Equal(0, runner.Calls);
    }

    [Fact]
    public async Task Nonexistent_executable_reports_ExecutableNotFound_without_running_and_the_result_helper_maps_it_to_a_domain_failure()
    {
        FakeProbeRunner runner = new();
        string missing = Path.Combine(Path.GetTempPath(), "qt-missing-" + Guid.NewGuid().ToString("N") + ".exe");
        ProbeClient client = new(runner, new ProbeOptions { ExecutablePath = missing });

        ProbeOutcome<QuotaResult> kimi = await client.FetchKimiAsync();
        Assert.Equal(ProbeStatus.ExecutableNotFound, kimi.Status);
        Assert.Equal(ProbeFailures.ExecutableNotFound, kimi.FailureCode);
        Assert.Equal(0, runner.Calls);

        QuotaResult domain = await client.FetchKimiResultAsync();
        Assert.Equal(ProbeFailures.ExecutableNotFound, domain.Error);
        Assert.True(domain.IsFailure);
        Assert.Empty(domain.Windows);
        Assert.Equal(new HeaderStamp("Fetch failed", true), StatusTexts.KimiHeader(domain, DateTimeOffset.Now));

        DeepseekResult deepseek = await client.FetchDeepSeekResultAsync();
        Assert.Equal(ProbeFailures.ExecutableNotFound, deepseek.BalanceError);
        Assert.Equal(ProbeFailures.ExecutableNotFound, deepseek.UsageError);
        Assert.True(deepseek.IsFailure);
        Assert.Equal(0, runner.Calls);
    }

    // ---- classification with the fake runner ---------------------------------

    [Fact]
    public async Task Nonzero_exit_is_a_failure_and_stdout_is_not_parsed()
    {
        using TempFile exe = new();
        FakeProbeRunner runner = new()
        {
            Handler = (_, _) => new ProbeProcessResult { ExitCode = 3, Stdout = KimiOkJson, HadStderr = true },
        };
        ProbeOutcome<QuotaResult> outcome = await Client(runner, exe.Path).FetchKimiAsync();

        Assert.Equal(ProbeStatus.NonZeroExit, outcome.Status);
        Assert.False(outcome.IsSuccess);
        Assert.Null(outcome.Value);
        Assert.Equal(3, outcome.ExitCode);
        Assert.True(outcome.HadStderr);
        Assert.Equal(ProbeFailures.NonZeroExit, outcome.FailureCode);
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("""{"windows": [], "fetchedAt": "not a date"}""")]
    [InlineData("""{"windows": {}, "fetchedAt": "2026-01-01T00:00:00Z"}""")]
    [InlineData("""{"unexpected": true}""")]
    public async Task Bad_json_or_wrong_shape_with_exit_zero_is_classified_as_InvalidJson(string stdout)
    {
        using TempFile exe = new();
        FakeProbeRunner runner = new()
        {
            Handler = (_, _) => new ProbeProcessResult { ExitCode = 0, Stdout = stdout },
        };
        ProbeOutcome<QuotaResult> outcome = await Client(runner, exe.Path).FetchKimiAsync();
        Assert.Equal(ProbeStatus.InvalidJson, outcome.Status);
        Assert.False(outcome.IsSuccess);
        Assert.Null(outcome.Value);
        Assert.Equal(0, outcome.ExitCode);
        Assert.Equal(ProbeFailures.InvalidJson, outcome.FailureCode);
    }

    [Fact]
    public async Task DeepSeek_bad_json_and_nonzero_exit_are_classified_the_same_way()
    {
        using TempFile exe = new();
        FakeProbeRunner runner = new()
        {
            Handler = (_, _) => new ProbeProcessResult { ExitCode = 0, Stdout = """{"balance": "oops", "fetchedAt": "2026-01-01T00:00:00Z"}""" },
        };
        ProbeOutcome<DeepseekResult> invalid = await Client(runner, exe.Path).FetchDeepSeekAsync();
        Assert.Equal(ProbeStatus.InvalidJson, invalid.Status);
        Assert.Equal(ProbeFailures.InvalidJson, invalid.FailureCode);

        runner.Handler = (_, _) => new ProbeProcessResult { ExitCode = 2, Stdout = DeepSeekOkJson };
        ProbeOutcome<DeepseekResult> nonzero = await Client(runner, exe.Path).FetchDeepSeekAsync();
        Assert.Equal(ProbeStatus.NonZeroExit, nonzero.Status);
        Assert.Equal(2, nonzero.ExitCode);
        Assert.Equal(ProbeFailures.NonZeroExit, nonzero.FailureCode);
    }

    [Fact]
    public async Task Timeout_and_cancellation_are_classified_and_mapped_to_distinct_failure_codes()
    {
        using TempFile exe = new();
        FakeProbeRunner runner = new();
        ProbeClient client = Client(runner, exe.Path);

        runner.Handler = (_, _) => new ProbeProcessResult { Started = true, TimedOut = true, ExitCode = null };
        ProbeOutcome<QuotaResult> timedOut = await client.FetchKimiAsync();
        Assert.Equal(ProbeStatus.TimedOut, timedOut.Status);
        Assert.Equal(ProbeFailures.TimedOut, timedOut.FailureCode);
        Assert.Null(timedOut.Value);

        runner.Handler = (_, _) => new ProbeProcessResult { Started = true, Canceled = true, ExitCode = null };
        ProbeOutcome<QuotaResult> canceled = await client.FetchKimiAsync();
        Assert.Equal(ProbeStatus.Canceled, canceled.Status);
        Assert.Equal(ProbeFailures.Canceled, canceled.FailureCode);

        // A token canceled before the call short-circuits without invoking the runner.
        int callsBefore = runner.Calls;
        using CancellationTokenSource preCanceled = new();
        preCanceled.Cancel();
        ProbeOutcome<QuotaResult> shortCircuited = await client.FetchKimiAsync(preCanceled.Token);
        Assert.Equal(ProbeStatus.Canceled, shortCircuited.Status);
        Assert.Equal(callsBefore, runner.Calls);
    }

    [Fact]
    public async Task A_runner_that_throws_cancellation_or_other_exceptions_is_normalized()
    {
        using TempFile exe = new();
        using CancellationTokenSource cts = new();
        cts.Cancel();
        ThrowingRunner cancellation = new(new OperationCanceledException());
        ProbeClient canceledClient = new(cancellation, new ProbeOptions { ExecutablePath = exe.Path });
        ProbeOutcome<QuotaResult> canceled = await canceledClient.FetchKimiAsync(cts.Token);
        Assert.Equal(ProbeStatus.Canceled, canceled.Status);

        ThrowingRunner timeout = new(new OperationCanceledException());
        ProbeClient timeoutClient = new(timeout, new ProbeOptions { ExecutablePath = exe.Path });
        ProbeOutcome<QuotaResult> timedOut = await timeoutClient.FetchKimiAsync();
        Assert.Equal(ProbeStatus.TimedOut, timedOut.Status);
        Assert.Equal(ProbeFailures.TimedOut, timedOut.FailureCode);

        ThrowingRunner borked = new(new InvalidOperationException("boom"));
        ProbeOutcome<DeepseekResult> startFailed = await new ProbeClient(borked, new ProbeOptions { ExecutablePath = exe.Path }).FetchDeepSeekAsync();
        Assert.Equal(ProbeStatus.StartFailed, startFailed.Status);
        Assert.Equal(ProbeFailures.StartFailed, startFailed.FailureCode);
    }

    [Fact]
    public async Task Start_failure_categories_are_classified()
    {
        using TempFile exe = new();
        FakeProbeRunner runner = new();
        ProbeClient client = Client(runner, exe.Path);

        runner.Handler = (_, _) => new ProbeProcessResult { Started = false, StartError = "file-not-found" };
        Assert.Equal(ProbeStatus.ExecutableNotFound, (await client.FetchKimiAsync()).Status);

        runner.Handler = (_, _) => new ProbeProcessResult { Started = false, StartError = "access-denied" };
        ProbeOutcome<QuotaResult> denied = await client.FetchKimiAsync();
        Assert.Equal(ProbeStatus.StartFailed, denied.Status);
        Assert.Equal(ProbeFailures.StartFailed, denied.FailureCode);

        runner.Handler = (_, _) => new ProbeProcessResult { Started = false, Canceled = true };
        Assert.Equal(ProbeStatus.Canceled, (await client.FetchKimiAsync()).Status);

        // "Started" but with no exit code and no timeout/cancel flag is still a start failure.
        runner.Handler = (_, _) => new ProbeProcessResult { Started = true, ExitCode = null };
        Assert.Equal(ProbeStatus.StartFailed, (await client.FetchKimiAsync()).Status);
    }

    [Fact]
    public async Task HadStderr_is_a_boolean_diagnostic_only()
    {
        using TempFile exe = new();
        FakeProbeRunner runner = new()
        {
            Handler = (_, _) => new ProbeProcessResult { ExitCode = 0, Stdout = KimiOkJson, HadStderr = true },
        };
        ProbeOutcome<QuotaResult> outcome = await Client(runner, exe.Path).FetchKimiAsync();
        Assert.Equal(ProbeStatus.Success, outcome.Status);
        Assert.True(outcome.HadStderr);
        // The only stderr-derived datum in the process result / outcome is the
        // boolean; neither type has a field that could carry stderr text.
        Assert.Equal([.. typeof(ProbeProcessResult).GetProperties().Select(p => p.Name).Where(n => n.Contains("Stderr", StringComparison.OrdinalIgnoreCase))], ["HadStderr"]);
        Assert.Equal([.. typeof(ProbeOutcome<QuotaResult>).GetProperties().Select(p => p.Name).Where(n => n.Contains("Stderr", StringComparison.OrdinalIgnoreCase))], ["HadStderr"]);
    }

    [Fact]
    public async Task Result_helpers_turn_probe_failures_into_domain_failures_that_replay_last_good()
    {
        using TempFile exe = new();
        DateTimeOffset now = new(2026, 12, 25, 18, 0, 0, TimeSpan.FromHours(8));
        DateTimeOffset earlier = now.AddHours(-6);

        QuotaResult lastKimi = new()
        {
            Windows =
            [
                new QuotaWindow { Kind = QuotaWindowKind.FiveHour, Percent = 5, ResetAt = now.AddHours(1) },
                new QuotaWindow { Kind = QuotaWindowKind.Monthly, Percent = 2 },
            ],
            Extra = new ExtraInfo { State = ExtraState.Ready, BalanceCents = 300 },
            FetchedAt = earlier,
        };
        DeepseekResult lastDeepSeek = new()
        {
            Balance = new BalanceInfo { IsAvailable = true, Currency = "CNY", Total = 46.81, Granted = 20, ToppedUp = 26.81 },
            Usage = new UsageInfo { MonthTokens = 100, MonthCost = 0.5 },
            FetchedAt = earlier,
        };

        FakeProbeRunner runner = new();
        runner.Handler = (_, _) => new ProbeProcessResult { Started = true, TimedOut = true };
        ProbeClient client = Client(runner, exe.Path);

        QuotaResult failedKimi = await client.FetchKimiResultAsync();
        Assert.Equal("probe-timeout", failedKimi.Error);
        Assert.True(failedKimi.IsFailure);
        QuotaResult mergedKimi = failedKimi.FillMissingFrom(lastKimi);
        Assert.Equal(lastKimi.Windows, mergedKimi.Windows);
        Assert.Equal(lastKimi.Extra, mergedKimi.Extra);
        Assert.Equal(earlier, mergedKimi.FetchedAt);
        Assert.Equal("Kimi 5h 5% · month 2% (fetch failed)", TrayTooltip.KimiLine(mergedKimi));
        Assert.Equal(new HeaderStamp("Fetch failed", true), StatusTexts.KimiHeader(mergedKimi, now));

        DeepseekResult failedDeepSeek = await client.FetchDeepSeekResultAsync();
        Assert.Equal("probe-timeout", failedDeepSeek.BalanceError);
        Assert.Equal("probe-timeout", failedDeepSeek.UsageError);
        Assert.True(failedDeepSeek.IsFailure);
        (DeepseekResult mergedDeepSeek, Refilled refilled) = failedDeepSeek.FillMissingFrom(lastDeepSeek);
        Assert.True(refilled.Balance);
        Assert.True(refilled.Usage);
        Assert.Equal(earlier, mergedDeepSeek.FetchedAt);
        Assert.Equal("DeepSeek ¥46.81 (fetch failed)", TrayTooltip.DeepSeekLine(mergedDeepSeek));
        Assert.Equal(new HeaderStamp("Fetch failed", true), StatusTexts.DeepSeekHeader(mergedDeepSeek, now));

        // A success passes the payload through untouched.
        runner.Handler = (_, _) => new ProbeProcessResult { ExitCode = 0, Stdout = DeepSeekOkJson };
        DeepseekResult ok = await client.FetchDeepSeekResultAsync();
        Assert.Equal("no-api-key", ok.BalanceError);
        Assert.Equal("no-user-token", ok.UsageError);
        Assert.False(ok.IsFailure);
    }

    // ---- real process runner (harmless scripts) ------------------------------

    private sealed class ScriptRunner(string scriptPath) : IProbeRunner
    {
        public ProbeProcessResult? LastProcessResult { get; private set; }
        private readonly ProcessProbeRunner _inner = new();

        public async Task<ProbeProcessResult> RunAsync(ProbeInvocation invocation, CancellationToken cancellationToken = default)
        {
            ProbeInvocation actual = OperatingSystem.IsWindows()
                ? invocation with
                {
                    ExecutablePath = Environment.GetEnvironmentVariable("ComSpec") is { Length: > 0 } cmd ? cmd : "cmd.exe",
                    Arguments = ["/d", "/c", scriptPath],
                }
                : invocation with { ExecutablePath = "/bin/sh", Arguments = [scriptPath] };
            ProbeProcessResult result = await _inner.RunAsync(actual, cancellationToken);
            LastProcessResult = result;
            return result;
        }
    }

    private sealed class TempDir : IDisposable
    {
        public string Path { get; } = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "qt-probe-scripts-" + Guid.NewGuid().ToString("N"));

        public TempDir() => Directory.CreateDirectory(Path);

        public string WriteScript(string name, string windowsBody, string unixBody)
        {
            string file = System.IO.Path.Combine(Path, OperatingSystem.IsWindows() ? name + ".cmd" : name + ".sh");
            string body = OperatingSystem.IsWindows() ? windowsBody : unixBody;
            File.WriteAllText(file, body, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            return file;
        }

        public void Dispose()
        {
            try
            {
                Directory.Delete(Path, recursive: true);
            }
            catch (IOException)
            {
                // best-effort cleanup of temp scripts
            }
        }
    }

    private static string ShellPath()
    {
        if (OperatingSystem.IsWindows())
        {
            return Environment.GetEnvironmentVariable("ComSpec") is { Length: > 0 } cmd ? cmd : "cmd.exe";
        }

        return "/bin/sh";
    }

    private static ProbeClient ScriptClient(ScriptRunner runner, TimeSpan? timeout = null) =>
        new(runner, new ProbeOptions { ExecutablePath = ShellPath(), Timeout = timeout ?? TimeSpan.FromSeconds(20) });

    private static void AssertOutcomeText(ProbeOutcome<QuotaResult> outcome, string marker)
    {
        Assert.DoesNotContain(marker, JsonSerializer.Serialize(outcome));
    }

    [Fact]
    public async Task Real_process_success_is_classified_as_Success_for_both_probe_flags()
    {
        using TempDir dir = new();
        string kimiScript = dir.WriteScript(
            "kimi-ok",
            "@echo off\r\necho " + KimiOkJson + "\r\nexit /b 0\r\n",
            "printf '%s\\n' '" + KimiOkJson + "'\n");
        ScriptRunner kimiRunner = new(kimiScript);
        ProbeOutcome<QuotaResult> kimi = await ScriptClient(kimiRunner).FetchKimiAsync();
        Assert.Equal(ProbeStatus.Success, kimi.Status);
        Assert.True(kimi.IsSuccess);
        Assert.NotNull(kimi.Value);
        Assert.Empty(kimi.Value!.Windows);
        Assert.Null(kimi.Value.Error);
        Assert.Equal(0, kimi.ExitCode);
        Assert.False(kimi.HadStderr);
        Assert.False(kimiRunner.LastProcessResult!.HadStderr);
        Assert.Contains("\"windows\"", kimiRunner.LastProcessResult.Stdout);

        string dsScript = dir.WriteScript(
            "deepseek-ok",
            "@echo off\r\necho " + DeepSeekOkJson + "\r\nexit /b 0\r\n",
            "printf '%s\\n' '" + DeepSeekOkJson + "'\n");
        ScriptRunner dsRunner = new(dsScript);
        ProbeOutcome<DeepseekResult> deepSeek = await ScriptClient(dsRunner).FetchDeepSeekAsync();
        Assert.Equal(ProbeStatus.Success, deepSeek.Status);
        Assert.NotNull(deepSeek.Value);
        Assert.Equal("no-api-key", deepSeek.Value!.BalanceError);
        Assert.Equal("no-user-token", deepSeek.Value.UsageError);
        Assert.False(deepSeek.Value.IsFailure);
    }

    [Fact]
    public async Task Real_process_nonzero_exit_is_classified_as_NonZeroExit()
    {
        using TempDir dir = new();
        string script = dir.WriteScript(
            "nonzero",
            "@echo off\r\necho " + KimiOkJson + "\r\nexit /b 7\r\n",
            "printf '%s\\n' '" + KimiOkJson + "'\nexit 7\n");
        ScriptRunner runner = new(script);
        ProbeOutcome<QuotaResult> outcome = await ScriptClient(runner).FetchKimiAsync();
        Assert.Equal(ProbeStatus.NonZeroExit, outcome.Status);
        Assert.Equal(7, outcome.ExitCode);
        Assert.Null(outcome.Value);
        Assert.Equal(ProbeFailures.NonZeroExit, outcome.FailureCode);
    }

    [Fact]
    public async Task Real_process_bad_json_is_classified_as_InvalidJson()
    {
        using TempDir dir = new();
        string script = dir.WriteScript(
            "bad-json",
            "@echo off\r\necho this is not json\r\nexit /b 0\r\n",
            "printf '%s\\n' 'this is not json'\n");
        ProbeOutcome<QuotaResult> outcome = await ScriptClient(new ScriptRunner(script)).FetchKimiAsync();
        Assert.Equal(ProbeStatus.InvalidJson, outcome.Status);
        Assert.Equal(0, outcome.ExitCode);
        Assert.Null(outcome.Value);
        Assert.Equal(ProbeFailures.InvalidJson, outcome.FailureCode);
    }

    [Fact]
    public async Task Real_process_stderr_is_discarded_and_only_its_presence_is_reported()
    {
        using TempDir dir = new();
        const string marker = "diagnostic-marker-SECRET-VALUE";
        string script = dir.WriteScript(
            "stderr",
            "@echo off\r\necho " + marker + " 1>&2\r\necho " + KimiOkJson + "\r\nexit /b 0\r\n",
            "printf '%s\\n' '" + marker + "' >&2\nprintf '%s\\n' '" + KimiOkJson + "'\n");
        ScriptRunner runner = new(script);
        ProbeOutcome<QuotaResult> outcome = await ScriptClient(runner).FetchKimiAsync();

        Assert.Equal(ProbeStatus.Success, outcome.Status);
        Assert.True(outcome.HadStderr);
        Assert.NotNull(outcome.Value);
        Assert.True(runner.LastProcessResult!.HadStderr);
        // The stderr text exists nowhere in the process result or the outcome.
        Assert.DoesNotContain(marker, JsonSerializer.Serialize(runner.LastProcessResult));
        Assert.DoesNotContain(marker, JsonSerializer.Serialize(outcome));
        Assert.DoesNotContain(marker, runner.LastProcessResult.Stdout);
    }

    [Fact]
    public async Task Real_process_timeout_kills_the_child_and_is_classified_as_TimedOut()
    {
        using TempDir dir = new();
        string script = dir.WriteScript(
            "hang",
            "@echo off\r\nping -n 30 127.0.0.1 >nul\r\n",
            "sleep 30\n");
        ScriptRunner runner = new(script);
        Stopwatch stopwatch = Stopwatch.StartNew();
        ProbeOutcome<QuotaResult> outcome = await ScriptClient(runner, TimeSpan.FromMilliseconds(700)).FetchKimiAsync();
        stopwatch.Stop();

        Assert.Equal(ProbeStatus.TimedOut, outcome.Status);
        Assert.Equal(ProbeFailures.TimedOut, outcome.FailureCode);
        Assert.Null(outcome.Value);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), "timeout path took " + stopwatch.Elapsed);
        Assert.True(runner.LastProcessResult!.TimedOut);
        Assert.False(runner.LastProcessResult.Canceled);
    }

    [Fact]
    public async Task Real_process_caller_cancellation_is_classified_as_Canceled()
    {
        using TempDir dir = new();
        string script = dir.WriteScript(
            "hang-cancel",
            "@echo off\r\nping -n 30 127.0.0.1 >nul\r\n",
            "sleep 30\n");
        ScriptRunner runner = new(script);
        using CancellationTokenSource cts = new();
        cts.CancelAfter(TimeSpan.FromMilliseconds(250));
        Stopwatch stopwatch = Stopwatch.StartNew();
        ProbeOutcome<QuotaResult> outcome = await ScriptClient(runner, TimeSpan.FromSeconds(15)).FetchKimiAsync(cts.Token);
        stopwatch.Stop();

        Assert.Equal(ProbeStatus.Canceled, outcome.Status);
        Assert.Equal(ProbeFailures.Canceled, outcome.FailureCode);
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), "cancel path took " + stopwatch.Elapsed);
        Assert.True(runner.LastProcessResult!.Canceled);
        Assert.False(runner.LastProcessResult.TimedOut);
    }

    [Fact]
    public async Task ProcessProbeRunner_reports_start_failures_and_pre_cancellation_without_starting_a_process()
    {
        ProcessProbeRunner runner = new();

        ProbeProcessResult empty = await runner.RunAsync(new ProbeInvocation { ExecutablePath = "   " });
        Assert.False(empty.Started);
        Assert.Equal("invalid-path", empty.StartError);

        ProbeProcessResult missing = await runner.RunAsync(new ProbeInvocation { ExecutablePath = Path.Combine(Path.GetTempPath(), "qt-missing-" + Guid.NewGuid().ToString("N")) });
        Assert.False(missing.Started);
        Assert.Equal("file-not-found", missing.StartError);

        using CancellationTokenSource cts = new();
        cts.Cancel();
        ProbeProcessResult canceled = await runner.RunAsync(new ProbeInvocation { ExecutablePath = ShellPath(), Arguments = ["/d", "/c", "exit", "0"] }, cts.Token);
        Assert.False(canceled.Started);
        Assert.True(canceled.Canceled);
    }
}
