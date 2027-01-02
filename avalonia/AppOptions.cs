using System;
using System.IO;
using System.Linq;
using QuotaTray.Avalonia.Models;

namespace QuotaTray.Avalonia;

/// <summary>
/// Where the panel's display data comes from. Live runs the existing
/// QuotaTray.exe probes (S3); Sample is the inert S1 fixture set kept for
/// reproducible screenshots.
/// </summary>
public enum PanelDataSource
{
    Live,
    Sample,
}

/// <summary>
/// Startup options. Defaults are the real runtime: follow the system theme,
/// Kimi tab, live probe data and a tray-only start. Forced theme, sample state,
/// --show and --report are DEBUG-only so a release build always runs defaults
/// (PLAN S1/S2/S3: stable screenshot/state reproduction from the CLI).
/// </summary>
public sealed record AppOptions
{
    public const string DefaultTheme = "system";

    public string Theme { get; init; } = DefaultTheme;
    public ProviderTab Tab { get; init; } = ProviderTab.Kimi;
    public KimiSampleState KimiState { get; init; } = KimiSampleState.Managed;
    public DeepSeekSampleState DeepSeekState { get; init; } = DeepSeekSampleState.Four;
    public PanelDataSource Source { get; init; } = PanelDataSource.Live;

    /// <summary>True when --theme was passed: the flag overrides the saved Theme.</summary>
    public bool ThemeSpecified { get; init; }

    /// <summary>True when --tab was passed: the flag overrides the saved ActiveTab.</summary>
    public bool TabSpecified { get; init; }

    /// <summary>DEBUG-only: open window(s) once the shell is up (settings|skills|login|menu).</summary>
    public string? OpenOnStart { get; init; }

    /// <summary>DEBUG-only: override the settings window's 90% work-area cap (DIP) for clamp tests.</summary>
    public double? SettingsMaxHeight { get; init; }

    /// <summary>DEBUG-only: open the panel once at startup instead of staying tray-only.</summary>
    public bool ShowOnStart { get; init; }

    /// <summary>DEBUG-only: keep the panel open when it loses focus (screenshot/report harnesses).</summary>
    public bool DisableAutoHide { get; init; }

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
    ///   --source live|sample       (sample, or any --kimi/--deepseek flag, uses sample data)
    ///   --kimi managed|wallet|legacy|empty|all-three
    ///   --deepseek four|no-key|error
    ///   --show                     (open the panel at startup; default is tray-only)
    ///   --no-autohide              (DEBUG: suppress focus-loss hiding for capture runs)
    ///   --report &lt;path&gt;            (geometry JSON; testing aid; implies --show)
    ///   --open settings|skills|login|menu (DEBUG: open window(s) at startup; comma-separated)
    ///   --settings-max-height &lt;dip&gt; (DEBUG: override the settings 90% work-area cap)
    /// Unknown or malformed arguments throw ArgumentException.
    /// </summary>
    private static AppOptions Parse(string[] args)
    {
        var options = Default;
        var explicitSource = false;
        var sampleFlag = false;
        var report = false;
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

                    options = options with { Theme = value, ThemeSpecified = true };
                    break;
                }
                case "--tab":
                {
                    var value = Next();
                    options = options with
                    {
                        TabSpecified = true,
                        Tab = value switch
                        {
                            "kimi" => ProviderTab.Kimi,
                            "deepseek" => ProviderTab.DeepSeek,
                            _ => throw new ArgumentException($"Invalid --tab '{value}' (expected kimi|deepseek)"),
                        },
                    };
                    break;
                }
                case "--source":
                {
                    var value = Next();
                    options = options with
                    {
                        Source = value switch
                        {
                            "live" => PanelDataSource.Live,
                            "sample" => PanelDataSource.Sample,
                            _ => throw new ArgumentException($"Invalid --source '{value}' (expected live|sample)"),
                        },
                    };
                    explicitSource = true;
                    break;
                }
                case "--kimi":
                {
                    var value = Next();
                    sampleFlag = true;
                    options = options with
                    {
                        KimiState = value switch
                        {
                            "managed" => KimiSampleState.Managed,
                            "wallet" => KimiSampleState.Wallet,
                            "legacy" => KimiSampleState.Legacy,
                            "empty" => KimiSampleState.Empty,
                            "all-three" => KimiSampleState.AllThree,
                            _ => throw new ArgumentException($"Invalid --kimi '{value}' (expected managed|wallet|legacy|empty|all-three)"),
                        },
                    };
                    break;
                }
                case "--deepseek":
                {
                    var value = Next();
                    sampleFlag = true;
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
                case "--show":
                    options = options with { ShowOnStart = true };
                    break;
                case "--no-autohide":
                    options = options with { DisableAutoHide = true };
                    break;
                case "--report":
                {
                    var value = Next();
                    if (string.IsNullOrWhiteSpace(value))
                    {
                        throw new ArgumentException("--report needs a file path");
                    }

                    options = options with { ReportPath = Path.GetFullPath(value) };
                    report = true;
                    break;
                }
                case "--open":
                {
                    var value = Next();
                    var tokens = value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
                    if (tokens.Length == 0 || tokens.Any(token => token is not ("settings" or "skills" or "login" or "menu")))
                    {
                        throw new ArgumentException($"Invalid --open '{value}' (expected settings|skills|login|menu, comma-separated)");
                    }

                    options = options with { OpenOnStart = string.Join(",", tokens) };
                    break;
                }
                case "--settings-max-height":
                {
                    var value = Next();
                    if (!double.TryParse(
                            value,
                            System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture,
                            out double cap)
                        || cap < 120
                        || cap > 10000)
                    {
                        throw new ArgumentException($"Invalid --settings-max-height '{value}' (expected 120..10000)");
                    }

                    options = options with { SettingsMaxHeight = cap };
                    break;
                }
                default:
                    throw new ArgumentException($"Unknown argument '{arg}'");
            }
        }

        // S1 screenshot/state scripts predate S3 and pass only sample flags or
        // --report. Keep them deterministic: any sample flag selects the full
        // sample set; --report implies showing the panel (tray-only otherwise).
        if (sampleFlag && !explicitSource)
        {
            options = options with { Source = PanelDataSource.Sample };
        }

        if (report)
        {
            options = options with { ShowOnStart = true, DisableAutoHide = true };
        }

        return options;
    }
}
