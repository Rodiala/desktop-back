using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

sealed class DesktopButton : Form
{
    const int PlaceIntervalMs = 100;
    const int VerifyDelayMs = 180;
    const int ToggleGraceMs = 900;
    const int ActionCenterMissDelayMs = 400;
    const int FullscreenHideDelayMs = 350;

    static readonly IntPtr HwndTopmost = new IntPtr(Native.HWND_TOPMOST);

    readonly Timer _timer = new Timer();
    readonly Timer _verifyTimer = new Timer();
    readonly Native.WinEventDelegate _fgHookProc;
    IntPtr _fgHook;
    bool _hover;
    bool _light;
    int _w, _h;
    int _tick;
    int _fsSince;
    int _acMissSince;
    int _graceUntil;
    Color _bg = Color.FromArgb(32, 32, 32);

    public DesktopButton()
    {
        FormBorderStyle = FormBorderStyle.None;
        ShowInTaskbar = false;
        StartPosition = FormStartPosition.Manual;
        TopMost = true;
        _light = IsLightTaskbar();

        _timer.Interval = PlaceIntervalMs;
        _timer.Tick += (s, e) => Place();

        _verifyTimer.Interval = VerifyDelayMs;
        _verifyTimer.Tick += (s, e) =>
        {
            _verifyTimer.Stop();
            WindowManager.FlushPendingVerify();
        };

        _fgHookProc = (hook, evt, hwnd, idObj, idChild, tid, time) => Place();
        _fgHook = Native.SetWinEventHook(
            Native.EVENT_SYSTEM_FOREGROUND,
            Native.EVENT_SYSTEM_FOREGROUND,
            IntPtr.Zero, _fgHookProc, 0, 0, 0);
        FormClosed += (s, e) =>
        {
            if (_fgHook != IntPtr.Zero)
            {
                Native.UnhookWinEvent(_fgHook);
                _fgHook = IntPtr.Zero;
            }
        };
    }

    protected override bool ShowWithoutActivation { get { return true; } }

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= Native.WS_EX_LAYERED | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE;
            return cp;
        }
    }

    static bool IsLightTaskbar()
    {
        try
        {
            using (RegistryKey k = Registry.CurrentUser.OpenSubKey(
                @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
            {
                object v = k == null ? null : k.GetValue("SystemUsesLightTheme");
                return v is int && (int)v == 1;
            }
        }
        catch { return false; }
    }

    // The Action Center button: child of TrayNotifyWnd, class TrayButton.
    static bool ActionCenterRect(out Native.RECT rect)
    {
        rect = new Native.RECT();
        IntPtr tb = Native.FindWindow("Shell_TrayWnd", null);
        if (tb == IntPtr.Zero) return false;

        IntPtr notify = Native.FindWindowEx(tb, IntPtr.Zero, "TrayNotifyWnd", null);
        if (notify == IntPtr.Zero) return false;

        IntPtr child = IntPtr.Zero;
        while ((child = Native.FindWindowEx(notify, child, "TrayButton", null)) != IntPtr.Zero)
        {
            Native.RECT r;
            if (Native.GetWindowRect(child, out r) && (r.Right - r.Left) >= 20)
            {
                rect = r;
                return true;
            }
        }
        return false;
    }

    // True when a fullscreen app owns the primary monitor: topmost overlay must not float over it.
    // Deliberately avoids SHQueryUserNotificationState because it reports fullscreen globally
    // (including games/videos on secondary monitors).
    bool FullscreenOnPrimary()
    {
        IntPtr tb = Native.FindWindow("Shell_TrayWnd", null);
        IntPtr fg = Native.GetForegroundWindow();
        if (tb == IntPtr.Zero || fg == IntPtr.Zero || fg == tb || fg == Handle) return false;

        StringBuilder cls = new StringBuilder(64);
        Native.GetClassName(fg, cls, 64);
        string c = cls.ToString();
        if (c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd")
            return false;
        if (c.StartsWith("Windows.UI.Core")) return false;

        IntPtr tbMon = Native.MonitorFromWindow(tb, Native.MONITOR_DEFAULTTONEAREST);
        if (Native.MonitorFromWindow(fg, Native.MONITOR_DEFAULTTONEAREST) != tbMon) return false;

        Native.MONITORINFO mi = new Native.MONITORINFO();
        mi.cbSize = Marshal.SizeOf(typeof(Native.MONITORINFO));
        if (!Native.GetMonitorInfo(tbMon, ref mi)) return false;

        Native.RECT w;
        if (!Native.GetWindowRect(fg, out w)) return false;
        if (w.Right - w.Left < 200 || w.Bottom - w.Top < 200) return false;

        bool covers = w.Left <= mi.rcMonitor.Left && w.Top <= mi.rcMonitor.Top &&
                      w.Right >= mi.rcMonitor.Right && w.Bottom >= mi.rcMonitor.Bottom;
        if (!covers) return false;

        return !WindowManager.IsShellProcess(fg);
    }

    public void Place()
    {
        // Right after a toggle the shell briefly reports odd foreground states
        // and Explorer re-lays out the tray; never hide during that window.
        int now = Environment.TickCount;
        bool grace = unchecked(now - _graceUntil) < 0;

        Native.RECT r;
        if (!ActionCenterRect(out r))
        {
            if (grace) return;
            if (_acMissSince == 0) _acMissSince = (now == 0) ? 1 : now;
            if (unchecked(now - _acMissSince) >= ActionCenterMissDelayMs) Hide();
            return;
        }
        _acMissSince = 0;

        if (!grace && FullscreenOnPrimary())
        {
            if (_fsSince == 0) _fsSince = (now == 0) ? 1 : now;
            if (unchecked(now - _fsSince) >= FullscreenHideDelayMs) { Hide(); return; }
        }
        else _fsSince = 0;

        int w = r.Right - r.Left;
        int h = r.Bottom - r.Top;
        if (w <= 0 || h <= 0) return;

        Native.SetWindowPos(Handle, HwndTopmost, r.Left, r.Top, w, h,
            Native.SWP_NOACTIVATE | Native.SWP_NOOWNERZORDER);
        Left = r.Left;
        Top = r.Top;

        bool sizeChanged = (w != _w || h != _h);
        if (sizeChanged)
        {
            _w = w; _h = h;
            _bg = SampleColor(r);
            Render();
        }
        else if (++_tick >= 8)
        {
            _tick = 0;
            Color c = SampleColor(r);
            if (Math.Abs(c.R - _bg.R) + Math.Abs(c.G - _bg.G) + Math.Abs(c.B - _bg.B) > 6)
            {
                _bg = c;
                Render();
            }
        }

        if (!Visible)
        {
            Render();
            Show();
        }
        if (!_timer.Enabled) _timer.Start();
    }

    // Sample the taskbar colour just left of the button slot so we blend in.
    static Color SampleColor(Native.RECT r)
    {
        try
        {
            int sx = Math.Max(0, r.Left - 34);
            int sy = r.Top + 2;
            using (Bitmap b = new Bitmap(30, 6))
            using (Graphics g = Graphics.FromImage(b))
            {
                g.CopyFromScreen(sx, sy, 0, 0, new Size(30, 6));
                // Taskbar is flat: the most frequent colour is the background,
                // so clock text and antialiasing in the patch do not skew it.
                Dictionary<int, int> counts = new Dictionary<int, int>();
                for (int y = 0; y < b.Height; y++)
                    for (int x = 0; x < b.Width; x++)
                    {
                        int key = b.GetPixel(x, y).ToArgb();
                        int n;
                        counts.TryGetValue(key, out n);
                        counts[key] = n + 1;
                    }
                int best = Color.FromArgb(16, 16, 16).ToArgb(), bestN = -1;
                foreach (KeyValuePair<int, int> kv in counts)
                    if (kv.Value > bestN) { bestN = kv.Value; best = kv.Key; }
                return Color.FromArgb(best);
            }
        }
        catch { return Color.FromArgb(16, 16, 16); }
    }

    Color GlyphColor()
    {
        return _light ? Color.FromArgb(232, 28, 28, 28) : Color.FromArgb(236, 240, 240, 240);
    }

    void Render()
    {
        if (_w <= 0 || _h <= 0) return;

        using (Bitmap bmp = new Bitmap(_w, _h, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(_bg);

            if (_hover)
            {
                int d = _light ? -12 : 12;
                using (GraphicsPath p = Round(new RectangleF(3.5f, 3.5f, _w - 8f, _h - 8f), 4f))
                using (SolidBrush b = new SolidBrush(Color.FromArgb(
                    Clamp(_bg.R + d), Clamp(_bg.G + d), Clamp(_bg.B + d))))
                    g.FillPath(b, p);
            }

            using (Pen pen = new Pen(GlyphColor(), 1.65f))
            {
                pen.LineJoin = LineJoin.Round;
                float cw = 19f, ch = 12.5f;
                float cx = (_w - cw) / 2f - 0.5f;
                float cy = (_h - ch) / 2f - 3.5f;

                using (GraphicsPath p = Round(new RectangleF(cx, cy, cw, ch), 2.5f))
                    g.DrawPath(pen, p);

                float mx = _w / 2f - 0.5f;
                g.DrawLine(pen, mx, cy + ch, mx, cy + ch + 3.2f);
                g.DrawLine(pen, mx - 4.6f, cy + ch + 3.2f, mx + 4.6f, cy + ch + 3.2f);
            }

            IntPtr screenDc = Native.GetDC(IntPtr.Zero);
            IntPtr memDc = Native.CreateCompatibleDC(screenDc);
            IntPtr hBmp = bmp.GetHbitmap(Color.FromArgb(0));
            IntPtr old = Native.SelectObject(memDc, hBmp);

            Native.SIZE size = new Native.SIZE { cx = _w, cy = _h };
            Native.POINT src = new Native.POINT { X = 0, Y = 0 };
            Native.POINT dst = new Native.POINT { X = Left, Y = Top };
            Native.BLENDFUNCTION blend = new Native.BLENDFUNCTION
            {
                BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = 255, AlphaFormat = 1
            };

            Native.UpdateLayeredWindow(Handle, screenDc, ref dst, ref size, memDc, ref src, 0, ref blend, Native.ULW_ALPHA);

            Native.SelectObject(memDc, old);
            Native.DeleteObject(hBmp);
            Native.DeleteDC(memDc);
            Native.ReleaseDC(IntPtr.Zero, screenDc);
        }
    }

    static int Clamp(int v) { return v < 0 ? 0 : (v > 255 ? 255 : v); }

    static GraphicsPath Round(RectangleF r, float rad)
    {
        GraphicsPath p = new GraphicsPath();
        float d = rad * 2;
        p.AddArc(r.X, r.Y, d, d, 180, 90);
        p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
        p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
        p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
        p.CloseFigure();
        return p;
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Native.WM_MOUSEMOVE && !_hover)
        {
            _hover = true;
            Native.TRACKMOUSEEVENT t = new Native.TRACKMOUSEEVENT
            {
                cbSize = Marshal.SizeOf(typeof(Native.TRACKMOUSEEVENT)),
                dwFlags = Native.TME_LEAVE,
                hwndTrack = Handle
            };
            Native.TrackMouseEvent(ref t);
            Render();
        }
        else if (m.Msg == Native.WM_MOUSELEAVE)
        {
            _hover = false;
            Render();
        }
        else if (m.Msg == Native.WM_LBUTTONUP)
        {
            _hover = false;
            Render();
            _graceUntil = unchecked(Environment.TickCount + ToggleGraceMs);
            Native.SetWindowPos(Handle, HwndTopmost, 0, 0, 0, 0,
                Native.SWP_NOACTIVATE | Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_NOOWNERZORDER);
            if (!WindowManager.HasSaved || WindowManager.HasOpenWindowOnPrimary(Handle))
            {
                _verifyTimer.Stop();
                WindowManager.ClearPendingVerify();
                WindowManager.Backto(Handle);
            }
            else
            {
                WindowManager.Restore(Handle);
                if (WindowManager.HasPendingVerify)
                {
                    _verifyTimer.Stop();
                    _verifyTimer.Start();
                }
            }
            Native.SetWindowPos(Handle, HwndTopmost, 0, 0, 0, 0,
                Native.SWP_NOACTIVATE | Native.SWP_NOSIZE | Native.SWP_NOMOVE | Native.SWP_NOOWNERZORDER);
        }
        else if (m.Msg == Native.WM_RBUTTONUP)
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Items.Add("Keluar", null, (s, e) => Close());
            menu.Show(Cursor.Position);
        }
        base.WndProc(ref m);
    }
}
