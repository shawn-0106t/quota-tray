using System;
using System.IO;
using QuotaTray.Avalonia.Models;

namespace QuotaTray.Avalonia;

/// <summary>
/// Startup options. Defaults are the real runtime: follow the system theme,
/// Kimi tab, managed Kimi sample and four-model DeepSeek sample. Forced theme
/// and state selection are DEBUG-only so a release build always runs defaults
/// (PLAN S1 acceptance: stable screenshot/state reproduction from the CLI).
/// </summary>
public sealed record AppOptions
{
    public const string DefaultTheme = "system";

    public string Theme { get; init; } = DefaultTheme;
    public ProviderTab Tab { get; init; } = ProviderTab.Kimi;
    public KimiSampleState KimiState { get; init; } = KimiSampleState.Managed;
    public DeepSeekSampleState DeepSeekState { get; init; } = DeepSeekSampleState.Four;

    /// <summary>Debug diagnostics: write measured geometry JSON to this path.</summary>
    public string? ReportPath { get; init; }

    public static AppOptions Default { get; } = new();

    public static AppOptions FromCommandLine(string[] args)
    {
#if DEBUG
        return Parse(args);
#else
        _ = args;
        return Default;
#endif
    }

    /// <summary>
    /// Debug CLI:
    ///   --theme system|light|dark
    ///   --tab kimi|deepseek
    ///   --kimi managed|wallet|legacy|empty
    ///   --deepseek four|no-key|error
    ///   --report &lt;path&gt;            (geometry JSON; testing aid)
    /// Unknown or malformed arguments throw ArgumentException.
    /// </summary>
    private static AppOptions Parse(string[] args)
    {
        var options = Default;
        for (var i = 0; i < args.Length; i++)
        {
            var arg = args[i];
            string Next()
            {
                if (i + 1 >= args.Length)
                {
                    throw new ArgumentException($"Missing value for {arg}");
                }

                return args[++i];
            }

            switch (arg)
            {
                case "--theme":
                {
                    var value = Next();
                    if (value is not ("system" or "light" or "dark"))
                    {
                        throw new ArgumentException($"Invalid --theme '{value}' (expected system|light|dark)");
                    }

                    options = options with { Theme = value };
                    break;
                }
                case "--tab":
                {
                    var value = Next();
                    options = options with
                    {
                        Tab = value switch
                        {
                            "kimi" => ProviderTab.Kimi,
                            "deepseek" => ProviderTab.DeepSeek,
                            _ => throw new ArgumentException($"Invalid --tab '{value}' (expected kimi|deepseek)"),
                        },
                    };
                    break;
                }
                case "--kimi":
                {
                    var value = Next();
                    options = options with
                    {
                        KimiState = value switch
                        {
                            "managed" => KimiSampleState.Managed,
                            "wallet" => KimiSampleState.Wallet,
                            "legacy" => KimiSampleState.Legacy,
                            "empty" => KimiSampleState.Empty,
                            _ => throw new ArgumentException($"Invalid --kimi '{value}' (expected managed|wallet|legacy|empty)"),
                        },
                    };
                    break;
                }
                case "--deepseek":
                {
                    var value = Next();
                    options = options with
                    {
                        DeepSeekState = value switch
                        {
                            "four" => DeepSeekSampleState.Four,
                            "no-key" => DeepSeekSampleState.NoKey,
                            "error" => DeepSeekSampleState.Error,
                            _ => throw new ArgumentException($"Invalid --deepseek '{value}' (expected four|no-key|error)"),
                        },
                    };
                    break;
                }
                case "--report":
                {
                    var value = Next();
                    if (string.IsNullOrWhiteSpace(value))
                    {
                        throw new ArgumentException("--report needs a file path");
                    }

                    options = options with { ReportPath = Path.GetFullPath(value) };
                    break;
                }
                default:
                    throw new ArgumentException($"Unknown argument '{arg}'");
            }
        }

        return options;
    }
}
