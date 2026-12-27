<p align="center">
  <img src="assets/desktop-back-logo.svg" width="84" height="84" alt="DesktopBack logo">
</p>

<h1 align="center">DesktopBack</h1>

<p align="center">
  Lightweight Windows taskbar button that toggles between your desktop and open windows — preserving monitor placement and Z-order.
</p>

<p align="center">
  <a href="https://github.com/Rodiala/desktop-back/releases/latest">
    <img src="https://img.shields.io/github/v/release/Rodiala/desktop-back?color=60A5FA&label=release" alt="Latest release">
  </a>
  <img src="https://img.shields.io/badge/platform-Windows_10%2F11-181A20" alt="Windows 10/11">
  <img src="https://img.shields.io/badge/size-~31_KB-1E293B" alt="~31 KB executable">
  <img src="https://img.shields.io/badge/dependencies-0-1E293B" alt="Zero dependencies">
  <a href="LICENSE">
    <img src="https://img.shields.io/badge/license-GPL--3.0-34D399" alt="GPL-3.0 license">
  </a>
</p>

<p align="center">
  <img src="docs/images/hero-preview.png" width="900" alt="DesktopBack sitting in the Windows taskbar Action Center slot with Idle, Hover, and Light/Dark theme states">
</p>

---

## Why DesktopBack?

Windows' built-in **Show desktop** (`Win+D`) sits as a tiny strip at the far corner and can disrupt multi-monitor maximized windows when toggling back. **DesktopBack** places a clean, theme-aware monitor button over the taskbar Action Center slot (`TrayNotifyWnd → TrayButton`) so you can clear and restore your workspace in one click without stealing focus.

<p align="center">
  <img src="docs/images/taskbar-live.png" width="338" alt="Unmodified live capture of DesktopBack sitting next to the Windows clock">
  <br>
  <sub>Unmodified live capture from a Windows 10/11 dark taskbar.</sub>
</p>

## How It Works

<p align="center">
  <img src="docs/images/toggle-flow.png" width="900" alt="Three-step toggle flow: Open Windows, Click to Back to Desktop, Click Again to Restore per monitor">
</p>

<p align="center">
  <img src="docs/images/multi-monitor.png" width="900" alt="Direct maximized window restore on the original monitor and primary-only fullscreen auto-hide comparison">
</p>

## Features

- **Single-click workspace toggle:** Minimizes eligible visible windows asynchronously (`SW_SHOWMINNOACTIVE`), then restores them per monitor in bottom-to-top Z-order and refocuses the previously active window.
- **Zero-bounce maximized restore:** Remaps `WINDOWPLACEMENT.rcNormalPosition` onto the window's original monitor via `MonitorGeometry.EnsureRectOnMonitor` before calling `SetWindowPlacement` (1 `WM_SIZE` directly on the target display, verified again at 180 ms).
- **Primary-only fullscreen auto-hide:** Hides after 350 ms only when a non-shell fullscreen app owns the primary monitor — deliberately avoiding global `SHQueryUserNotificationState` so fullscreen games or videos on secondary monitors keep the button visible.
- **Seamless native appearance:** Samples a `30×6` strip to the left of the slot to match the taskbar background color, renders a subtle `±12` RGB hover pill without taking focus (`WS_EX_NOACTIVATE`), and follows `SystemUsesLightTheme`.
- **Tiny footprint:** Zero external dependencies — compiles with Windows' built-in .NET Framework 4.x `csc.exe` into a ~31 KB executable.

## Install

Download `DesktopBack-Setup-1.0.0.exe` (or the standalone `DesktopBack.exe`) from [Releases](https://github.com/Rodiala/desktop-back/releases/latest).

- Installs per-user (no admin required) to `%LOCALAPPDATA%\Programs\DesktopBack`.
- Optional **Start DesktopBack automatically when Windows signs in** checkbox (`HKCU\...\Run`).
- Automatically closes any running `DesktopBack.exe` instance during install, upgrade, or uninstall.
- Right-click the taskbar monitor button and choose **Keluar** to exit.

> **Note:** DesktopBack overlays the Action Center slot on the primary Windows taskbar (`Shell_TrayWnd → TrayNotifyWnd → TrayButton`). It stays hidden for 400 ms+ if that slot is unavailable, and uses a 900 ms grace period after toggling so Explorer tray updates do not make it flicker.

## Build From Source

Requires Windows with .NET Framework 4.x (preinstalled on Windows 10/11). Building the installer also requires [Inno Setup 6](https://jrsoftware.org/isinfo.php).

```powershell
# Compile binary only -> dist\DesktopBack.exe
.\scripts\build.ps1

# Compile binary and installer -> dist\DesktopBack-Setup-1.0.0.exe
.\scripts\build.ps1 -Version 1.0.0 -Installer

# Run geometry and multi-monitor restore smoke tests
.\scripts\test.ps1
```

## Project Structure

```text
desktop-back/
├── .github/workflows/release.yml   # Tag-triggered Windows build, smoke tests & release
├── assets/
│   ├── desktop-back.ico            # Application and installer icon
│   └── desktop-back-logo.svg       # Vector logo for README
├── docs/images/
│   ├── hero-preview.png            # Hero showcase with taskbar capture & button states
│   ├── taskbar-live.png            # Unmodified live taskbar crop
│   ├── toggle-flow.png             # Single-click minimize/restore flow diagram
│   └── multi-monitor.png           # Maximized restore & fullscreen auto-hide visuals
├── installer/desktop-back.iss      # Inno Setup 6 per-user installer script
├── scripts/
│   ├── build.ps1                   # Build DesktopBack.exe (+ version stamping & installer)
│   └── test.ps1                    # Geometry and restore smoke checks
├── src/
│   ├── Native.cs                   # Win32 P/Invokes, structs, and constants
│   ├── MonitorGeometry.cs          # Monitor rect normalization helper
│   ├── WindowManager.cs            # Window capture, minimize, and restore logic
│   ├── DesktopButton.cs            # Layered taskbar overlay and GDI+ rendering
│   └── Program.cs                  # Entry point, DPI setup, single-instance mutex
├── CHANGELOG.md
├── LICENSE
└── README.md
```

## Release

Push a `v*` tag (for example `v1.0.0`) to trigger [`.github/workflows/release.yml`](.github/workflows/release.yml), which builds `DesktopBack.exe` and `DesktopBack-Setup-<version>.exe` stamped with the tag version, runs `scripts/test.ps1`, and publishes a GitHub Release with notes from `CHANGELOG.md`.

## License

Copyright (C) 2026 Rodiala. Licensed under the [GNU GPL v3.0](LICENSE).
