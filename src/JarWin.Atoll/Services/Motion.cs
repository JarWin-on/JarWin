using System.Windows;

namespace JarWin.Atoll.Services;

/// <summary>Respects the Windows animation-effects accessibility setting, as the original Atoll does.</summary>
public static class Motion
{
    public static bool Reduced => !SystemParameters.ClientAreaAnimation;
}
