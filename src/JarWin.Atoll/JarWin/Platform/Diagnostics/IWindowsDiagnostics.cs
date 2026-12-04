namespace JarWin.Platform.Diagnostics;

public interface IWindowsDiagnostics
{
    Task<IReadOnlyList<WindowsDiagnosticResult>> RunDiagnosticsAsync(
        CancellationToken cancellationToken = default);
}
