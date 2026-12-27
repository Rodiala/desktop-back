using System;
using System.Reflection;
using System.Threading;
using System.Windows.Forms;

[assembly: AssemblyTitle("DesktopBack")]
[assembly: AssemblyDescription("Lightweight Windows taskbar button that toggles between desktop and open windows per monitor.")]
[assembly: AssemblyProduct("DesktopBack")]
[assembly: AssemblyCompany("Rodiala")]

static class Program
{
    [STAThread]
    static void Main()
    {
        try { Native.SetProcessDPIAware(); } catch { }
        bool created;
        using (Mutex mtx = new Mutex(true, "DesktopBack.Single.Instance", out created))
        {
            if (!created) return;
            Application.EnableVisualStyles();
            DesktopButton button = new DesktopButton();
            button.Place();
            Application.Run(button);
        }
    }
}
