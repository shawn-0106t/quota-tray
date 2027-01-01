namespace QuotaTray.Avalonia.Core;

/// <summary>
/// Runs the existing Quota Tray exe's headless self-checks and classifies the
/// result. Thread-safe and UI-framework free: every method is safe to await
/// from a background task; no SynchronizationContext is captured (all awaits
/// use <c>ConfigureAwait(false)</c>).
///
/// Resolution order for the exe: <see cref="ProbeOptions.ExecutablePath"/> when
/// non-blank, else <c>QUOTA_TRAY_PROBE_EXE</c>, else <see cref="ProbeStatus.NotConfigured"/>.
/// The probe is started with exactly one argument (<c>--test-fetch</c> or
/// <c>--test-deepseek</c>), never <c>--verbose</c>. Only stdout is parsed;
/// stderr is discarded (a boolean "had stderr" diagnostic remains). Exit code 0
/// with valid JSON of the expected shape is a success even when the JSON
/// carries a provider error such as <c>no-token</c> — that is data for
/// <see cref="StatusTexts.KimiHeader"/> / <see cref="TrayTooltip"/> to render.
/// Non-zero exit, timeout, cancellation, unparseable or wrong-shaped JSON,
/// missing exe and start failures are all failure classifications.
/// </summary>
public sealed class ProbeClient
{
    private readonly IProbeRunner _runner;
    private readonly ProbeOptions _options;
    private readonly Func<string, string?> _environment;

    /// <param name="runner">Process runner; <see cref="ProcessProbeRunner"/> in the app, a fake in tests.</param>
    /// <param name="options">Explicit path / timeout overrides.</param>
    /// <param name="getEnvironmentVariable">Environment lookup seam (defaults to <see cref="Environment.GetEnvironmentVariable(string)"/>).</param>
    public ProbeClient(
        IProbeRunner runner,
        ProbeOptions? options = null,
        Func<string, string?>? getEnvironmentVariable = null)
    {
        _runner = runner ?? throw new ArgumentNullException(nameof(runner));
        _options = options ?? new ProbeOptions();
        _environment = getEnvironmentVariable ?? Environment.GetEnvironmentVariable;
    }

    /// <summary>The path a probe would run right now, or null when unset.</summary>
    public string? ResolveExecutablePath() => ProbeLocator.Resolve(_options.ExecutablePath, _environment);

    /// <summary>Run <c>--test-fetch</c> and return the classified outcome.</summary>
    public Task<ProbeOutcome<QuotaResult>> FetchKimiAsync(CancellationToken cancellationToken = default) =>
        RunAsync<QuotaResult>(ProbeKind.Kimi, ProbeJson.TryParseQuota, cancellationToken);

    /// <summary>Run <c>--test-deepseek</c> and return the classified outcome.</summary>
    public Task<ProbeOutcome<DeepseekResult>> FetchDeepSeekAsync(CancellationToken cancellationToken = default) =>
        RunAsync<DeepseekResult>(ProbeKind.DeepSeek, ProbeJson.TryParseDeepSeek, cancellationToken);

    /// <summary>
    /// Convenience for view models: a successful payload, or a
    /// <see cref="QuotaResult"/> carrying a <c>probe-*</c> failure code
    /// (<see cref="ProbeFailures"/>) when the probe itself failed. Feed the
    /// result through <see cref="QuotaResult.FillMissingFrom"/> to keep the
    /// last-good snapshot.
    /// </summary>
    public async Task<QuotaResult> FetchKimiResultAsync(CancellationToken cancellationToken = default)
    {
        ProbeOutcome<QuotaResult> outcome = await FetchKimiAsync(cancellationToken).ConfigureAwait(false);
        return outcome.IsSuccess ? outcome.Value! : QuotaResult.Failure(outcome.FailureCode ?? ProbeFailures.Failed);
    }

    /// <summary>
    /// Convenience for view models: a successful payload, or a
    /// <see cref="DeepseekResult"/> with both halves failed under the
    /// <c>probe-*</c> code. Feed through <see cref="DeepseekResult.FillMissingFrom"/>
    /// to keep the last-good snapshot (and skip caching a carried usage half).
    /// </summary>
    public async Task<DeepseekResult> FetchDeepSeekResultAsync(CancellationToken cancellationToken = default)
    {
        ProbeOutcome<DeepseekResult> outcome = await FetchDeepSeekAsync(cancellationToken).ConfigureAwait(false);
        return outcome.IsSuccess ? outcome.Value! : DeepseekResult.Failure(outcome.FailureCode ?? ProbeFailures.Failed);
    }

    private async Task<ProbeOutcome<T>> RunAsync<T>(
        ProbeKind kind, ProbePayloadParser<T> parser, CancellationToken cancellationToken)
        where T : class
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return new ProbeOutcome<T> { Status = ProbeStatus.Canceled };
        }

        string? executable = ResolveExecutablePath();
        if (executable is null)
        {
            return new ProbeOutcome<T> { Status = ProbeStatus.NotConfigured };
        }

        if (!File.Exists(executable))
        {
            return new ProbeOutcome<T> { Status = ProbeStatus.ExecutableNotFound };
        }

        TimeSpan timeout = _options.Timeout is { } configured && configured > TimeSpan.Zero
            ? configured
            : ProbeKinds.DefaultTimeout(kind);

        ProbeInvocation invocation = new()
        {
            ExecutablePath = executable,
            Arguments = [ProbeKinds.Argument(kind)],
            Timeout = timeout,
        };

        ProbeProcessResult process;
        try
        {
            process = await _runner.RunAsync(invocation, cancellationToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // A runner that throws on cancellation/timeout is normalized.
            return new ProbeOutcome<T>
            {
                Status = cancellationToken.IsCancellationRequested ? ProbeStatus.Canceled : ProbeStatus.TimedOut,
            };
        }
        catch (Exception)
        {
            return new ProbeOutcome<T> { Status = ProbeStatus.StartFailed };
        }

        return Classify(process, parser, cancellationToken.IsCancellationRequested);
    }

    /// <summary>
    /// Pure classification of one process result. Internal: tests exercise it
    /// directly and through <see cref="FetchKimiAsync"/>.
    /// </summary>
    internal static ProbeOutcome<T> Classify<T>(
        ProbeProcessResult? process, ProbePayloadParser<T> parser, bool callerCanceled = false)
        where T : class
    {
        if (process is null)
        {
            return new ProbeOutcome<T> { Status = ProbeStatus.StartFailed };
        }

        if (!process.Started)
        {
            if (process.Canceled) return new ProbeOutcome<T> { Status = ProbeStatus.Canceled };
            ProbeStatus status = process.StartError == "file-not-found"
                ? ProbeStatus.ExecutableNotFound
                : ProbeStatus.StartFailed;
            return new ProbeOutcome<T> { Status = status };
        }

        if (process.TimedOut)
        {
            return new ProbeOutcome<T> { Status = ProbeStatus.TimedOut, HadStderr = process.HadStderr };
        }

        if (process.Canceled || callerCanceled)
        {
            return new ProbeOutcome<T> { Status = ProbeStatus.Canceled, HadStderr = process.HadStderr };
        }

        if (process.ExitCode is not { } exitCode)
        {
            return new ProbeOutcome<T> { Status = ProbeStatus.StartFailed, HadStderr = process.HadStderr };
        }

        if (exitCode != 0)
        {
            return new ProbeOutcome<T>
            {
                Status = ProbeStatus.NonZeroExit,
                ExitCode = exitCode,
                HadStderr = process.HadStderr,
            };
        }

        if (!parser(process.Stdout, out T? value) || value is null)
        {
            return new ProbeOutcome<T>
            {
                Status = ProbeStatus.InvalidJson,
                ExitCode = exitCode,
                HadStderr = process.HadStderr,
            };
        }

        return new ProbeOutcome<T>
        {
            Status = ProbeStatus.Success,
            Value = value,
            ExitCode = exitCode,
            HadStderr = process.HadStderr,
        };
    }
}
