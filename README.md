# DesktopBack

Lightweight Windows utility that sits over the taskbar Action Center slot and toggles between the desktop and your previously open windows per monitor.

## Features

- Single-click toggle between **Back to desktop** and **Restore** with Z-order preserved per monitor.
- Restores maximized windows directly on their original monitor without bouncing through the primary display.
- Automatically hides when a fullscreen app owns the primary monitor (without reacting to secondary-monitor fullscreen).
- Matches the taskbar background color and respects Windows light/dark taskbar theme.
- Zero external dependencies — compiles with built-in .NET Framework 4.x (`csc.exe`) into a ~31 KB executable.

## Install

Download `DesktopBack-Setup-1.0.0.exe` from Releases and run it.

- Per-user install (no admin required) to `%LOCALAPPDATA%\Programs\DesktopBack`.
- Optional **Start DesktopBack automatically when Windows signs in** task.
- Right-click the taskbar icon and choose **Keluar** to exit.

## Project Structure

```text
desktop-back/
├── .github/workflows/release.yml   # Tag-triggered Windows build & release
├── assets/desktop-back.ico         # Application and installer icon
├── installer/desktop-back.iss      # Inno Setup 6 installer script
├── scripts/
│   ├── build.ps1                   # Build DesktopBack.exe (+ optional installer)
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

## Build From Source

Requires Windows with .NET Framework 4.x (preinstalled on Windows 10/11). Building the installer also requires [Inno Setup 6](https://jrsoftware.org/isinfo.php).

```powershell
# Compile binary only -> dist\DesktopBack.exe
.\scripts\build.ps1

# Compile binary and installer -> dist\DesktopBack-Setup-1.0.0.exe
.\scripts\build.ps1 -Version 1.0.0 -Installer

# Run smoke tests against dist\DesktopBack.exe
.\scripts\test.ps1
```

## Release

Push a `v*` tag (for example `v1.0.0`) to trigger `.github/workflows/release.yml`, which builds `DesktopBack.exe` and `DesktopBack-Setup-<version>.exe`, runs `scripts/test.ps1`, and publishes a GitHub Release.

## License

[MIT](LICENSE)
