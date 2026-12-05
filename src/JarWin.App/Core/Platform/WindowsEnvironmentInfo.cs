
using System.Runtime.InteropServices;

namespace JarWin.Platform;

public sealed record WindowsEnvironmentInfo(
    Version Version,
    int BuildNumber,
    Architecture Architecture,
    bool IsAdministrator);
