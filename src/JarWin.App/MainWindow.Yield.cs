using System.Diagnostics;
using System.Windows;
using DynamicIsland.Services;

namespace DynamicIsland;

/// <summary>
/// Staying out of the way of other programs.
/// Yield: a cursor flying onto the folded island over another window (a game's mouse, a hand on its way to the
/// tabs) finds it nearly transparent and its clicks go through to the window under it; resting on it, or the
/// very top edge, brings it back (<see cref="CursorYield"/>). In a full-screen game it stays out of the way.
/// A place for each program: moved while a program is in front, the island remembers that place and floats
/// there whenever that program comes to the front, and back to its usual place for the others.
/// </summary>
public partial class MainWindow
{
    private bool _fullscreenFront;
    private bool _testFrontApps;      // tests: the front program comes from the test, not from Windows

    // the program in front (process name, lower case; null: the desktop or nothing) and whose place the island is at
    private string? _frontApp;
    private string? _placeOwner;
    private uint _frontPid;
    private string? _frontPidName;

    /// <summary>The program in front, by process name (lower case); null for the desktop, the taskbar, a minimized window.</summary>
    private string? AppOf(IntPtr fg)
    {
        if (fg == IntPtr.Zero || Native.IsIconic(fg)) return null;
        if (Native.ClassName(fg) is "Progman" or "WorkerW" or "Shell_TrayWnd" or "Shell_SecondaryTrayWnd") return null;
        Native.GetWindowThreadProcessId(fg, out uint pid);
        if (pid == 0) return null;
        if (pid != _frontPid)
        {
            _frontPid = pid;
            try { using var proc = Process.GetProcessById((int)pid); _frontPidName = proc.ProcessName.ToLowerInvariant(); }
            catch (Exception e) { _frontPidName = null; Log.Write("place per app: no name for pid " + pid + ": " + e.Message); }
        }
        return _frontPidName;
    }

    /// <summary>From the 4-a-second watch: the front program changed? Float to its place (or back to the usual one).</summary>
    private void WatchFrontApp(IntPtr fg)
    {
        if (_testFrontApps || fg == _hwnd || (fg != IntPtr.Zero && OwnsWindow(fg))) return;   // our own window in front: the program before it still counts
        OnFrontApp(AppOf(fg));
    }

    private void OnFrontApp(string? app)
    {
        if (app == _frontApp) return;
        _frontApp = app;
        if (!_settings.PlacePerApp || _dragging || _hidden || _editMode) return;
        string? slot = app != null && _settings.AppPlaces.ContainsKey(app) ? app : null;
        if (slot == _placeOwner) return;
        _placeOwner = slot;
        FloatToPlace();
    }

    /// <summary>A drag begins: the place it ends at belongs to the program in front (or is the usual one).</summary>
    private void OnDragStarted() => _placeOwner = _settings.PlacePerApp ? _frontApp : null;

    private (double Cx, double Top) PlaceOf(string? slot) =>
        slot != null && _settings.AppPlaces.TryGetValue(slot, out var at) && at.Length == 2
            ? (at[0], at[1])
            : (_settings.CenterX ?? SystemParameters.PrimaryScreenWidth / 2, _settings.Top ?? 0);

    private void FloatToPlace()
    {
        var (cx, top) = PlaceOf(_placeOwner);
        _px.Snap(Left);
        _py.Snap(Top);
        _px.Target = cx - Width / 2;
        _py.Target = _settings.Docked ? MonitorTop() : top;
        _posActive = true;
        StartRendering();
    }

    /// <summary>"Align to centre" while a program has its own place: forget that place, back to the usual one.</summary>
    private bool ForgetAppPlace()
    {
        if (_placeOwner == null) return false;
        _settings.AppPlaces.Remove(_placeOwner);
        _placeOwner = null;
        _settings.Save();
        FloatToPlace();
        Kick(3);
        return true;
    }
}
