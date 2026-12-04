using System.Security.Principal;
using System.Runtime.InteropServices;

namespace JarWin.Platform;

public sealed class WindowsEnvironmentService : IWindowsEnvironment
{
    public WindowsEnvironmentInfo GetEnvironmentInfo()
    {
        var version = Environment.OSVersion.Version;
        using var identity = WindowsIdentity.GetCurrent();
        var principal = new WindowsPrincipal(identity);
        var isAdministrator = principal.IsInRole(WindowsBuiltInRole.Administrator);
        return new WindowsEnvironmentInfo(version, version.Build,
            RuntimeInformation.OSArchitecture, isAdministrator);
    }
}
