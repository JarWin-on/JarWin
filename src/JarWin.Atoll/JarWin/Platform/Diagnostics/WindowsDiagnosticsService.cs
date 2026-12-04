using System.Runtime.InteropServices;
using Microsoft.Extensions.Logging;

namespace JarWin.Platform.Diagnostics;

public sealed class WindowsDiagnosticsService : IWindowsDiagnostics
{
    private readonly IWindowsEnvironment _windowsEnvironment;
    private readonly FileSystemDiagnostics _fileSystemDiagnostics;
    private readonly ILogger<WindowsDiagnosticsService> _logger;

    public WindowsDiagnosticsService(IWindowsEnvironment windowsEnvironment,
        FileSystemDiagnostics fileSystemDiagnostics, ILogger<WindowsDiagnosticsService> logger)
    {
        _windowsEnvironment = windowsEnvironment;
        _fileSystemDiagnostics = fileSystemDiagnostics;
        _logger = logger;
    }

    public async Task<IReadOnlyList<WindowsDiagnosticResult>> RunDiagnosticsAsync(
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var results = new List<WindowsDiagnosticResult>();
        if (!OperatingSystem.IsWindows())
        {
            results.Add(new("Operating system", false, "Unsupported operating system detected."));
            return results;
        }

        var environment = _windowsEnvironment.GetEnvironmentInfo();
        results.Add(new("Operating system", true, "Windows detected.",
            $"Version: {environment.Version}; build: {environment.BuildNumber}"));
        var architectureSupported = environment.Architecture is Architecture.X64 or Architecture.Arm64;
        results.Add(new("System architecture", architectureSupported,
            architectureSupported ? "Architecture is supported." : "Architecture is not currently supported.",
            environment.Architecture.ToString()));
        results.Add(new("Administrator privileges", environment.IsAdministrator,
            environment.IsAdministrator ? "JarWin is running as administrator." : "JarWin is not elevated.",
            environment.IsAdministrator ? "Administrative privileges are available."
                : "Some system operations may require elevation through UAC."));
        results.Add(await _fileSystemDiagnostics.CheckLocalAppDataAsync(cancellationToken));

        foreach (var result in results)
            _logger.LogInformation("Windows diagnostic {CheckName}; success={IsSuccessful}; {Message}; {Details}",
                result.CheckName, result.IsSuccessful, result.Message, result.Details);
        return results;
    }
}
