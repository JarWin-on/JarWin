
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace JarWin.Platform.Diagnostics;

public interface IWindowsDiagnostics
{
    Task<IReadOnlyList<WindowsDiagnosticResult>> RunDiagnosticsAsync(
        CancellationToken cancellationToken = default);
}
