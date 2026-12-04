using System.Diagnostics;

namespace DynamicIsland.Services;

/// <summary>Power actions and battery status for the System page.</summary>
public static class ControlCenter
{
    public static void Sleep() => System.Windows.Forms.Application.SetSuspendState(System.Windows.Forms.PowerState.Suspend, false, false);

    public static void Restart() => Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 0") { UseShellExecute = false, CreateNoWindow = true });

    public static void ShutDown() => Process.Start(new ProcessStartInfo("shutdown.exe", "/s /t 0") { UseShellExecute = false, CreateNoWindow = true });

    /// <summary>Battery percent and charging, or null on a desktop PC.</summary>
    public static (int Percent, bool Charging)? Battery()
    {
        var s = System.Windows.Forms.SystemInformation.PowerStatus;
        if (s.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) || s.BatteryLifePercent > 1.0f) return null;
        return ((int)Math.Round(s.BatteryLifePercent * 100), s.PowerLineStatus == System.Windows.Forms.PowerLineStatus.Online);
    }
}
