namespace DynamicIsland;

/// <summary>
/// The entry point for JarWin and its elevated helper operations.
/// </summary>
public static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        // the two steps that need administrator rights, started through UAC by the app itself
        if (args.Length > 0 && args[0] == "--perf-log-users") return Services.FpsMeter.RunGrant(args);
        if (args.Length > 0 && args[0] == "--eq-access") return Services.EqualizerApo.RunGrant(args);
        var app = new App();
        app.InitializeComponent();
        return app.Run();
    }
}
