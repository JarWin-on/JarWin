
using System;
using System.Security.Principal;
using System.Runtime.InteropServices;

namespace JarWin.Platform;

public sealed class WindowsEnvironmentService : IWindowsEnvironment
{
    public WindowsEnvironmentInfo GetEnvironmentInfo()
    {
        Version version = Environment.OSVersion.Version;

        using WindowsIdentity identity = WindowsIdentity.GetCurrent();

        WindowsPrincipal principal = new(identity);

        bool isAdministrator = principal.IsInRole(
            WindowsBuiltInRole.Administrator);

        return new WindowsEnvironmentInfo(
            Version: version,
            BuildNumber: version.Build,
            Architecture: RuntimeInformation.OSArchitecture,
            IsAdministrator: isAdministrator);
    }
}
