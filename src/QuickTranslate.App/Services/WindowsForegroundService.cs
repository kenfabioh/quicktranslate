using System.Diagnostics;
using QuickTranslate.App.Interop;
using QuickTranslate.Core.Workflow;

namespace QuickTranslate.App.Services;

public sealed class WindowsForegroundService : IForegroundWindowService
{
    public ForegroundWindowInfo? GetForeground()
    {
        var hwnd = NativeMethods.GetForegroundWindow();
        if (hwnd == IntPtr.Zero) return null;

        NativeMethods.GetWindowThreadProcessId(hwnd, out var pid);
        if (pid == 0) return null;

        try
        {
            using var process = Process.GetProcessById((int)pid);
            return new ForegroundWindowInfo(hwnd.ToInt64(), process.ProcessName);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return null;
        }
    }

    public static bool IsOwnProcess(ForegroundWindowInfo info)
    {
        NativeMethods.GetWindowThreadProcessId(new IntPtr(info.Handle), out var pid);
        return pid == (uint)Environment.ProcessId;
    }
}
