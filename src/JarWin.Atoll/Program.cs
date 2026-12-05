namespace DynamicIsland;

/// <summary>
/// The entry point for JarWin and its elevated helper operations.
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // Old Claude/Codex hooks may still invoke --hook before the next normal JarWin start.
        // Remove those registrations and exit without starting the WPF application.
        if (args.Length > 0 && args[0] == "--hook")
        {
            Services.LegacyAgentHooksCleanup.Run();
            if (args.Contains("--src") &&
                args.ElementAtOrDefault(Array.IndexOf(args, "--src") + 1) == "codex" &&
                args.ElementAtOrDefault(1) == "Stop")
                Console.Write("{}");
            return 0;
        }
        // the two steps that need administrator rights, started through UAC by the app itself
        if (args.Length > 0 && args[0] == "--perf-log-users") return Services.FpsMeter.RunGrant(args);
        if (args.Length > 0 && args[0] == "--eq-access") return Services.EqualizerApo.RunGrant(args);
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
