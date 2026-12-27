using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;

static class WindowManager
{
    public struct SavedWindow
    {
        public IntPtr Hwnd;
        public IntPtr Monitor;
        public bool Zoomed;
        public bool HasRect;
        public Native.RECT Rect;
        public bool HasPlacement;
        public Native.WINDOWPLACEMENT Placement;
    }

    static readonly List<SavedWindow> _saved = new List<SavedWindow>();
    static readonly List<SavedWindow> _pendingVerify = new List<SavedWindow>();
    static IntPtr _prevForeground = IntPtr.Zero;

    public static bool HasSaved { get { return _saved.Count > 0; } }
    public static bool HasPendingVerify { get { return _pendingVerify.Count > 0; } }

    public static void ClearPendingVerify()
    {
        _pendingVerify.Clear();
    }

    public static void FlushPendingVerify()
    {
        for (int i = 0; i < _pendingVerify.Count; i++)
            FixMonitorMismatch(_pendingVerify[i]);
        _pendingVerify.Clear();
    }

    public static void Backto(IntPtr self)
    {
        _prevForeground = Native.GetForegroundWindow();
        _saved.Clear();

        Native.EnumWindows((h, l) =>
        {
            if (CanMinimize(h, self))
            {
                Native.RECT rect;
                bool hasRect = Native.GetWindowRect(h, out rect);
                Native.WINDOWPLACEMENT wp = new Native.WINDOWPLACEMENT();
                wp.length = Marshal.SizeOf(typeof(Native.WINDOWPLACEMENT));
                bool hasWp = Native.GetWindowPlacement(h, ref wp);
                _saved.Add(new SavedWindow
                {
                    Hwnd = h,
                    Monitor = Native.MonitorFromWindow(h, Native.MONITOR_DEFAULTTONEAREST),
                    Zoomed = Native.IsZoomed(h),
                    HasRect = hasRect,
                    Rect = rect,
                    HasPlacement = hasWp,
                    Placement = wp
                });
            }
            return true;
        }, IntPtr.Zero);

        foreach (SavedWindow w in _saved)
            Native.ShowWindowAsync(w.Hwnd, Native.SW_SHOWMINNOACTIVE);
    }

    public static void Restore(IntPtr self)
    {
        IntPtr target = IntPtr.Zero;
        if (_prevForeground != IntPtr.Zero && Native.IsWindow(_prevForeground) && !IsShellWindow(_prevForeground, self))
        {
            for (int i = 0; i < _saved.Count; i++)
            {
                if (_saved[i].Hwnd == _prevForeground)
                {
                    target = _prevForeground;
                    break;
                }
            }
        }
        if (target == IntPtr.Zero)
        {
            for (int i = 0; i < _saved.Count; i++)
            {
                if (Native.IsWindow(_saved[i].Hwnd))
                {
                    target = _saved[i].Hwnd;
                    break;
                }
            }
        }

        // Group windows by their original monitor and restore bottom-to-top Z-order
        // per monitor asynchronously so each monitor only animates its own windows.
        List<IntPtr> monitors = new List<IntPtr>();
        for (int i = _saved.Count - 1; i >= 0; i--)
        {
            IntPtr m = _saved[i].Monitor;
            if (!monitors.Contains(m)) monitors.Add(m);
        }

        foreach (IntPtr m in monitors)
        {
            for (int i = _saved.Count - 1; i >= 0; i--)
            {
                SavedWindow w = _saved[i];
                if (w.Monitor != m || w.Hwnd == target) continue;
                RestoreSavedWindow(w, false);
            }
        }

        if (target != IntPtr.Zero && Native.IsWindow(target))
        {
            SavedWindow targetSaved = new SavedWindow { Hwnd = target };
            for (int i = 0; i < _saved.Count; i++)
            {
                if (_saved[i].Hwnd == target)
                {
                    targetSaved = _saved[i];
                    break;
                }
            }
            RestoreSavedWindow(targetSaved, true);
            ForceForeground(target);
        }

        _pendingVerify.Clear();
        for (int i = 0; i < _saved.Count; i++)
        {
            if (_saved[i].HasRect && _saved[i].Monitor != IntPtr.Zero)
                _pendingVerify.Add(_saved[i]);
        }

        _prevForeground = IntPtr.Zero;
        _saved.Clear();
    }

    public static void RestoreSavedWindow(SavedWindow w, bool sync)
    {
        if (!Native.IsWindow(w.Hwnd)) return;
        if (!Native.IsIconic(w.Hwnd)) return;

        if (w.HasPlacement && w.Zoomed)
        {
            Native.WINDOWPLACEMENT wp = w.Placement;
            wp.length = Marshal.SizeOf(typeof(Native.WINDOWPLACEMENT));
            wp.rcNormalPosition = MonitorGeometry.EnsureRectOnMonitor(wp.rcNormalPosition, w.Monitor);
            wp.ptMinPosition = new Native.POINT { X = -1, Y = -1 };
            wp.ptMaxPosition = new Native.POINT { X = -1, Y = -1 };
            wp.flags = Native.WPF_RESTORETOMAXIMIZED;
            if (!sync) wp.flags |= Native.WPF_ASYNCWINDOWPLACEMENT;
            wp.showCmd = Native.SW_SHOWMAXIMIZED;
            Native.SetWindowPlacement(w.Hwnd, ref wp);
        }
        else
        {
            int cmd = w.Zoomed ? Native.SW_SHOWMAXIMIZED : Native.SW_RESTORE;
            if (sync) Native.ShowWindow(w.Hwnd, cmd);
            else Native.ShowWindowAsync(w.Hwnd, cmd);
        }

        if (sync) FixMonitorMismatch(w);
    }

    public static void FixMonitorMismatch(SavedWindow w)
    {
        if (!Native.IsWindow(w.Hwnd) || Native.IsIconic(w.Hwnd)) return;
        if (!w.HasRect || w.Monitor == IntPtr.Zero) return;
        if (Native.MonitorFromWindow(w.Hwnd, Native.MONITOR_DEFAULTTONEAREST) == w.Monitor) return;

        Native.SetWindowPos(w.Hwnd, IntPtr.Zero,
            w.Rect.Left, w.Rect.Top,
            w.Rect.Right - w.Rect.Left, w.Rect.Bottom - w.Rect.Top,
            Native.SWP_NOZORDER | Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        if (w.Zoomed) Native.ShowWindowAsync(w.Hwnd, Native.SW_SHOWMAXIMIZED);
    }

    public static bool HasOpenWindowOnPrimary(IntPtr self)
    {
        IntPtr primary = Native.MonitorFromWindow(IntPtr.Zero, Native.MONITOR_DEFAULTTOPRIMARY);
        bool found = false;
        Native.EnumWindows((h, l) =>
        {
            if (CanMinimize(h, self) && Native.MonitorFromWindow(h, Native.MONITOR_DEFAULTTONEAREST) == primary)
            {
                found = true;
                return false;
            }
            return true;
        }, IntPtr.Zero);
        return found;
    }

    public static bool IsShellProcess(IntPtr hwnd)
    {
        uint pid;
        Native.GetWindowThreadProcessId(hwnd, out pid);
        if (pid == 0) return false;

        IntPtr h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
        if (h == IntPtr.Zero) return false;
        try
        {
            StringBuilder sb = new StringBuilder(260);
            int size = 260;
            if (!Native.QueryFullProcessImageName(h, 0, sb, ref size)) return false;
            string exe = Path.GetFileName(sb.ToString());
            return exe.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase)
                || exe.Equals("ShellExperienceHost.exe", StringComparison.OrdinalIgnoreCase)
                || exe.Equals("SearchApp.exe", StringComparison.OrdinalIgnoreCase)
                || exe.Equals("SearchHost.exe", StringComparison.OrdinalIgnoreCase)
                || exe.Equals("StartMenuExperienceHost.exe", StringComparison.OrdinalIgnoreCase)
                || exe.Equals("TextInputHost.exe", StringComparison.OrdinalIgnoreCase);
        }
        finally { Native.CloseHandle(h); }
    }

    static bool IsShellWindow(IntPtr h, IntPtr self)
    {
        if (h == self) return true;
        StringBuilder sb = new StringBuilder(64);
        Native.GetClassName(h, sb, 64);
        string c = sb.ToString();
        return c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd";
    }

    static void ForceForeground(IntPtr h)
    {
        uint me = Native.GetCurrentThreadId();
        IntPtr fg = Native.GetForegroundWindow();
        uint dummy;
        uint fgTid = fg != IntPtr.Zero ? Native.GetWindowThreadProcessId(fg, out dummy) : 0;
        uint targetTid = Native.GetWindowThreadProcessId(h, out dummy);
        bool attFg = false, attTarget = false;
        try
        {
            if (fgTid != 0 && fgTid != me)
                attFg = Native.AttachThreadInput(me, fgTid, true);
            if (targetTid != 0 && targetTid != me && targetTid != fgTid)
                attTarget = Native.AttachThreadInput(me, targetTid, true);

            Native.BringWindowToTop(h);
            Native.SetForegroundWindow(h);
        }
        catch { }
        finally
        {
            if (attTarget) Native.AttachThreadInput(me, targetTid, false);
            if (attFg) Native.AttachThreadInput(me, fgTid, false);
        }
    }

    static bool CanMinimize(IntPtr h, IntPtr self)
    {
        if (h == self) return false;
        if (!Native.IsWindowVisible(h)) return false;
        if (Native.IsIconic(h)) return false;
        if (Native.GetWindow(h, Native.GW_OWNER) != IntPtr.Zero) return false;
        int ex = Native.GetWindowLong(h, Native.GWL_EXSTYLE);
        if ((ex & Native.WS_EX_TOOLWINDOW) != 0) return false;

        int cloaked;
        if (Native.DwmGetWindowAttribute(h, Native.DWMWA_CLOAKED, out cloaked, 4) == 0 && cloaked != 0)
            return false;

        StringBuilder sb = new StringBuilder(64);
        Native.GetClassName(h, sb, 64);
        string c = sb.ToString();
        if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd"
            || c == "NotifyIconOverflowWindow" || c == "TopLevelWindowForOverflowXamlIsland") return false;
        if (c.StartsWith("Windows.UI.Core")) return false;

        Native.RECT r;
        if (!Native.GetWindowRect(h, out r)) return false;
        if (r.Right - r.Left < 64 || r.Bottom - r.Top < 64) return false;
        return true;
    }
}
