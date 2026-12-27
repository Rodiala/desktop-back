using System;
using System.Runtime.InteropServices;

static class MonitorGeometry
{
    // Ensures WINDOWPLACEMENT.rcNormalPosition (workspace coordinates) maps onto targetMon
    // so SetWindowPlacement does not briefly maximize a secondary-monitor window on the primary monitor.
    public static Native.RECT EnsureRectOnMonitor(Native.RECT norm, IntPtr targetMon)
    {
        if (targetMon == IntPtr.Zero) return norm;

        IntPtr primary = Native.MonitorFromWindow(IntPtr.Zero, Native.MONITOR_DEFAULTTOPRIMARY);
        Native.MONITORINFO pmi = new Native.MONITORINFO();
        pmi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO));
        Native.MONITORINFO tmi = new Native.MONITORINFO();
        tmi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO));
        if (!Native.GetMonitorInfo(primary, ref pmi) || !Native.GetMonitorInfo(targetMon, ref tmi))
            return norm;

        int wx = pmi.rcWork.Left - pmi.rcMonitor.Left;
        int wy = pmi.rcWork.Top - pmi.rcMonitor.Top;
        Native.RECT screenNorm = new Native.RECT
        {
            Left = norm.Left + wx,
            Top = norm.Top + wy,
            Right = norm.Right + wx,
            Bottom = norm.Bottom + wy
        };
        if (Native.MonitorFromRect(ref screenNorm, Native.MONITOR_DEFAULTTONEAREST) == targetMon)
            return norm;

        int workW = tmi.rcWork.Right - tmi.rcWork.Left;
        int workH = tmi.rcWork.Bottom - tmi.rcWork.Top;
        int nw = Math.Min(Math.Max(100, norm.Right - norm.Left), workW);
        int nh = Math.Min(Math.Max(100, norm.Bottom - norm.Top), workH);
        int sl = tmi.rcWork.Left + (workW - nw) / 2;
        int st = tmi.rcWork.Top + (workH - nh) / 2;
        return new Native.RECT
        {
            Left = sl - wx,
            Top = st - wy,
            Right = sl - wx + nw,
            Bottom = st - wy + nh
        };
    }
}
