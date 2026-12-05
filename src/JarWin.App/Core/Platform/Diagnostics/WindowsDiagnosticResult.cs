
namespace JarWin.Platform.Diagnostics;

public sealed record WindowsDiagnosticResult(
    string CheckName,
    bool IsSuccessful,
    string Message,
    string? Details = null);
