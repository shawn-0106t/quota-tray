using System.ComponentModel;
using System.Diagnostics;
using System.Text;

namespace QuotaTray.Avalonia.Core;

/// <summary>
/// Default <see cref="IProbeRunner"/>: starts the probe executable directly
/// (no shell, <c>ArgumentList</c> only), redirects stdout/stderr, enforces the
/// timeout by killing the whole process tree, and honours caller cancellation.
///
/// Security: the command line contains only <c>--test-fetch</c> or
/// <c>--test-deepseek</c>; stdout is the only channel the client parses, and
/// stderr content is read solely to know whether anything was written — it is
/// never stored in the result, logged or returned. The probe exe itself never
/// prints tokens (it prints the serialized result with error codes only), and
/// this runner never adds <c>--verbose</c>.
/// </summary>
public sealed class ProcessProbeRunner : IProbeRunner
{
    private static readonly TimeSpan KillGrace = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan DrainGrace = TimeSpan.FromSeconds(5);

    public async Task<ProbeProcessResult> RunAsync(ProbeInvocation invocation, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(invocation);

        if (cancellationToken.IsCancellationRequested)
        {
            return new ProbeProcessResult { Started = false, Canceled = true };
        }

        string path = invocation.ExecutablePath;
        if (string.IsNullOrWhiteSpace(path))
        {
            return new ProbeProcessResult { Started = false, StartError = "invalid-path" };
        }

        if (!File.Exists(path))
        {
            return new ProbeProcessResult { Started = false, StartError = "file-not-found" };
        }

        ProcessStartInfo startInfo = new()
        {
            FileName = path,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            RedirectStandardInput = false,
            CreateNoWindow = true,
            StandardOutputEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            StandardErrorEncoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
        };
        foreach (string argument in invocation.Arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        Process? process;
        try
        {
            process = Process.Start(startInfo);
        }
        catch (Win32Exception ex)
        {
            return new ProbeProcessResult { Started = false, StartError = MapNativeError(ex.NativeErrorCode) };
        }
        catch (Exception ex) when (ex is InvalidOperationException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new ProbeProcessResult { Started = false, StartError = "start-failed" };
        }

        if (process is null)
        {
            return new ProbeProcessResult { Started = false, StartError = "start-failed" };
        }

        using (process)
        {
            // Drain both pipes concurrently so neither can fill and block the child.
            Task<string> stdoutTask = process.StandardOutput.ReadToEndAsync();
            Task<string> stderrTask = process.StandardError.ReadToEndAsync();

            bool timedOut = false;
            bool canceled = false;
            using CancellationTokenSource timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (invocation.Timeout > TimeSpan.Zero)
            {
                timeout.CancelAfter(invocation.Timeout);
            }

            try
            {
                await process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Caller cancellation wins over the timeout when both are set.
                if (cancellationToken.IsCancellationRequested)
                {
                    canceled = true;
                }
                else
                {
                    timedOut = true;
                }

                TryKillTree(process);
                try
                {
                    await process.WaitForExitAsync(CancellationToken.None).WaitAsync(KillGrace).ConfigureAwait(false);
                }
                catch (Exception)
                {
                    // Already gone, or the kill did not land in time; either way the
                    // outcome is a timeout/cancel, never a parsed payload.
                }
            }
            catch (InvalidOperationException)
            {
                // No process associated with the object anymore.
            }

            if (timedOut || canceled)
            {
                // Abandoned pipe readers are observed so a later ObjectDisposedException
                // from disposing the process cannot go unobserved.
                Observe(stdoutTask);
                Observe(stderrTask);
                return new ProbeProcessResult
                {
                    Started = true,
                    ExitCode = null,
                    Stdout = string.Empty,
                    TimedOut = timedOut,
                    Canceled = canceled,
                    HadStderr = false,
                };
            }

            string stdout = string.Empty;
            try
            {
                stdout = await stdoutTask.WaitAsync(DrainGrace).ConfigureAwait(false);
            }
            catch (Exception)
            {
                stdout = string.Empty;
            }

            bool hadStderr = false;
            try
            {
                string stderr = await stderrTask.WaitAsync(KillGrace).ConfigureAwait(false);
                hadStderr = stderr.Length > 0;
            }
            catch (Exception)
            {
                hadStderr = false;
            }

            int? exitCode = null;
            try
            {
                if (process.HasExited)
                {
                    exitCode = process.ExitCode;
                }
            }
            catch (InvalidOperationException)
            {
                exitCode = null;
            }

            return new ProbeProcessResult
            {
                Started = true,
                ExitCode = exitCode,
                Stdout = stdout,
                HadStderr = hadStderr,
            };
        }
    }

    private static void TryKillTree(Process process)
    {
        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or Win32Exception or NotSupportedException)
        {
            // The process may have exited between the check and the kill.
        }
    }

    private static void Observe(Task task)
    {
        _ = task.ContinueWith(
            static completed => { _ = completed.Exception; },
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static string MapNativeError(int nativeErrorCode) => nativeErrorCode switch
    {
        2 or 3 => "file-not-found",
        5 => "access-denied",
        193 => "invalid-image",
        _ => "start-failed",
    };
}
