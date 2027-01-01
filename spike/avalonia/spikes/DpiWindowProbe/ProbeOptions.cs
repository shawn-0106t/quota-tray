namespace DpiWindowProbe;

internal sealed record ProbeOptions(string Mode, string ReadyPath, string ExitFlagPath, string OutPath)
{
    public static ProbeOptions FromCommandLine()
    {
        var args = Environment.GetCommandLineArgs();
        var mode = "donotround";
        var ready = string.Empty;
        var exit = string.Empty;
        var output = string.Empty;
        for (var i = 1; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--mode" when i + 1 < args.Length:
                    mode = args[++i];
                    break;
                case "--ready" when i + 1 < args.Length:
                    ready = args[++i];
                    break;
                case "--exit" when i + 1 < args.Length:
                    exit = args[++i];
                    break;
                case "--out" when i + 1 < args.Length:
                    output = args[++i];
                    break;
            }
        }

        return new ProbeOptions(mode, ready, exit, output);
    }
}
