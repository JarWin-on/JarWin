
using Serilog;
using Serilog.Events;
using System.IO;

namespace JarWin.Logging;

public static class SerilogConfiguration
{
    public static ILogger CreateLogger()
    {
        string logDirectory = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "JarWin",
            "Logs");

        Directory.CreateDirectory(logDirectory);

        string logFilePath = Path.Combine(
            logDirectory,
            "jarwin-.log");

        return new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override(
                "Microsoft",
                LogEventLevel.Warning)
            .WriteTo.File(
                path: logFilePath,
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                shared: false,
                outputTemplate:
                    "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} " +
                    "[{Level:u3}] {SourceContext} {Message:lj}" +
                    "{NewLine}{Exception}")
            .CreateLogger();
    }
}
