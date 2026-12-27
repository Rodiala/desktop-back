param(
    [string]$ExePath = (Join-Path (Split-Path -Parent $PSScriptRoot) "dist\DesktopBack.exe")
)

$ErrorActionPreference = "Stop"
if (-not (Test-Path $ExePath)) {
    throw "Binary not found: $ExePath. Run scripts\build.ps1 first."
}

$asm = [Reflection.Assembly]::LoadFile((Resolve-Path $ExePath).Path)
$flags = [Reflection.BindingFlags]"Static,NonPublic,Public"
$geom = $asm.GetType("MonitorGeometry")
$wm = $asm.GetType("WindowManager")
$nat = $asm.GetType("Native")

$ensure = $geom.GetMethod("EnsureRectOnMonitor", $flags)
$restore = $wm.GetMethod("RestoreSavedWindow", $flags)
$rectT = $nat.GetNestedType("RECT", $flags)
$wpT = $nat.GetNestedType("WINDOWPLACEMENT", $flags)
$ptT = $nat.GetNestedType("POINT", $flags)
$savedT = $wm.GetNestedType("SavedWindow", $flags)
$mfn = $nat.GetMethod("MonitorFromRect", $flags)
$setWp = $nat.GetMethod("SetWindowPlacement", $flags)
$getWp = $nat.GetMethod("GetWindowPlacement", $flags)
$swAsync = $nat.GetMethod("ShowWindowAsync", $flags)
$swPos = $nat.GetMethod("SetWindowPos", $flags)
$monWin = $nat.GetMethod("MonitorFromWindow", $flags)
$getRect = $nat.GetMethod("GetWindowRect", $flags)
$isZoomed = $nat.GetMethod("IsZoomed", $flags)

function MakeRect($l, $t, $r, $b) {
    $o = [Activator]::CreateInstance($rectT)
    $rectT.GetField("Left").SetValue($o, [int]$l)
    $rectT.GetField("Top").SetValue($o, [int]$t)
    $rectT.GetField("Right").SetValue($o, [int]$r)
    $rectT.GetField("Bottom").SetValue($o, [int]$b)
    return $o
}
function FmtRect($o) {
    return ("({0},{1},{2},{3})" -f $rectT.GetField("Left").GetValue($o), $rectT.GetField("Top").GetValue($o), $rectT.GetField("Right").GetValue($o), $rectT.GetField("Bottom").GetValue($o))
}
function MonOf($r) { return $mfn.Invoke($null, @($r, [uint32]2)) }

Add-Type -ReferencedAssemblies System.Windows.Forms,System.Drawing @"
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

public class DesktopBackSmokeForm : Form {
    public List<string> Log = new List<string>();
    [DllImport("user32.dll")] public static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
    [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();

    public DesktopBackSmokeForm() {
        FormBorderStyle = FormBorderStyle.Sizable;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        Opacity = 0.01;
        Text = "DesktopBackSmoke";
    }
    protected override bool ShowWithoutActivation { get { return true; } }
    protected override void WndProc(ref Message m) {
        base.WndProc(ref m);
        if (m.Msg == 0x0005) {
            int w = (int)(m.LParam.ToInt64() & 0xFFFF);
            int h = (int)((m.LParam.ToInt64() >> 16) & 0xFFFF);
            Log.Add(string.Format("t={0}({1}x{2})@{3}", m.WParam, w, h, MonitorFromWindow(Handle, 2)));
        }
    }
}
"@
[DesktopBackSmokeForm]::SetProcessDPIAware() | Out-Null

$screens = [Windows.Forms.Screen]::AllScreens
$primary = [Windows.Forms.Screen]::PrimaryScreen
$priMon = MonOf (MakeRect ($primary.WorkingArea.Left + 50) ($primary.WorkingArea.Top + 50) ($primary.WorkingArea.Left + 300) ($primary.WorkingArea.Top + 300))

# 1. MonitorGeometry.EnsureRectOnMonitor checks across connected screens
$keepRect = MakeRect ($primary.WorkingArea.Left + 100) ($primary.WorkingArea.Top + 100) ($primary.WorkingArea.Left + 700) ($primary.WorkingArea.Top + 500)
$kept = $ensure.Invoke($null, @($keepRect, $priMon))
if ((FmtRect $kept) -ne (FmtRect $keepRect)) { throw "FAIL keep->primary" }

$zeroMon = $ensure.Invoke($null, @($keepRect, [IntPtr]::Zero))
if ((FmtRect $zeroMon) -ne (FmtRect $keepRect)) { throw "FAIL zeroMonitor" }

$passed = 2
foreach ($scr in $screens) {
    $wa = $scr.WorkingArea
    $mon = MonOf (MakeRect ($wa.Left + 20) ($wa.Top + 20) ($wa.Left + 200) ($wa.Top + 200))
    $wide = MakeRect ($primary.WorkingArea.Left + 10) ($primary.WorkingArea.Top + 10) ($primary.WorkingArea.Left + 2500) ($primary.WorkingArea.Top + 1400)
    $degen = MakeRect 50 50 50 50
    $r1 = $ensure.Invoke($null, @($wide, $mon))
    $r2 = $ensure.Invoke($null, @($degen, $mon))
    if ((MonOf $r1) -ne $mon) { throw "FAIL wide->$($scr.DeviceName)" }
    if ((MonOf $r2) -ne $mon) { throw "FAIL degen->$($scr.DeviceName)" }
    $passed += 2
}
Write-Host "MonitorGeometry checks: $passed/$passed pass"

# 2. RestoreSavedWindow checks across connected screens (sync=True first, then sync=False)
function Pump($ms) {
    $end = [Environment]::TickCount + $ms
    while (([Environment]::TickCount - $end) -lt 0) {
        [Windows.Forms.Application]::DoEvents()
        Start-Sleep -Milliseconds 10
    }
}

$stale = MakeRect ($primary.WorkingArea.Left + 120) ($primary.WorkingArea.Top + 80) ($primary.WorkingArea.Left + 920) ($primary.WorkingArea.Top + 620)
$restoreChecks = 0
foreach ($scr in $screens) {
    $wa = $scr.WorkingArea
    foreach ($syncMode in @($true, $false)) {
        $f = New-Object DesktopBackSmokeForm
        $f.Bounds = New-Object Drawing.Rectangle ($primary.WorkingArea.Left + 120), ($primary.WorkingArea.Top + 80), 800, 540
        $f.Show(); Pump 25

        $wp = [Activator]::CreateInstance($wpT)
        $wpSize = [Runtime.InteropServices.Marshal]::SizeOf($wp)
        $wpT.GetField("length").SetValue($wp, $wpSize)
        $gargs = @($f.Handle, $wp); [void]$getWp.Invoke($null, $gargs); $wp = $gargs[1]
        $wpT.GetField("rcNormalPosition").SetValue($wp, $stale)
        $pt = [Activator]::CreateInstance($ptT); $ptT.GetField("X").SetValue($pt, -1); $ptT.GetField("Y").SetValue($pt, -1)
        $wpT.GetField("ptMaxPosition").SetValue($wp, $pt)
        $wpT.GetField("flags").SetValue($wp, 2)
        $wpT.GetField("showCmd").SetValue($wp, 3)
        [void]$setWp.Invoke($null, @($f.Handle, $wp)); Pump 25

        [void]$swPos.Invoke($null, @($f.Handle, [IntPtr]::Zero, ($wa.Left - 8), ($wa.Top - 8), ($wa.Width + 16), ($wa.Height + 16), [uint32]0x0014)); Pump 25
        $origMon = $monWin.Invoke($null, @($f.Handle, [uint32]2))
        $wp0 = [Activator]::CreateInstance($wpT); $wpT.GetField("length").SetValue($wp0, $wpSize)
        $gargs0 = @($f.Handle, $wp0); [void]$getWp.Invoke($null, $gargs0); $wp0 = $gargs0[1]
        $rr = [Activator]::CreateInstance($rectT); $rargs = @($f.Handle, $rr); [void]$getRect.Invoke($null, $rargs); $rr = $rargs[1]

        [void]$swAsync.Invoke($null, @($f.Handle, 7)); Pump 80
        $f.Log.Clear()

        $sw = [Activator]::CreateInstance($savedT)
        $savedT.GetField("Hwnd").SetValue($sw, $f.Handle)
        $savedT.GetField("Monitor").SetValue($sw, $origMon)
        $savedT.GetField("Zoomed").SetValue($sw, $true)
        $savedT.GetField("HasRect").SetValue($sw, $true)
        $savedT.GetField("Rect").SetValue($sw, $rr)
        $savedT.GetField("HasPlacement").SetValue($sw, $true)
        $savedT.GetField("Placement").SetValue($sw, $wp0)

        [void]$restore.Invoke($null, @($sw, $syncMode)); Pump 100
        $afterMon = $monWin.Invoke($null, @($f.Handle, [uint32]2))
        $zoom = $isZoomed.Invoke($null, @($f.Handle))
        $events = ($f.Log -join " -> ")
        $f.Close(); $f.Dispose()

        if ($afterMon -ne $origMon -or -not $zoom -or $f.Log.Count -ne 1) {
            throw "FAIL $($scr.DeviceName) sync=$syncMode monMatch=$($afterMon -eq $origMon) zoomed=$zoom events=[$events]"
        }
        Write-Host ("{0} sync={1}: monMatch=True zoomed=True events=[{2}]" -f $scr.DeviceName, $syncMode, $events)
        $restoreChecks++
    }
}
Write-Host "RestoreSavedWindow checks: $restoreChecks/$restoreChecks pass"
