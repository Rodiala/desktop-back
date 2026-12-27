# Changelog

## v1.0.0

- Organized source into modular C# files (`Native`, `MonitorGeometry`, `WindowManager`, `DesktopButton`, `Program`).
- Fixed secondary-monitor maximized windows jumping to the primary monitor and triggering a double `WM_SIZE` on restore by mapping `WINDOWPLACEMENT.rcNormalPosition` onto the target monitor before calling `SetWindowPlacement`.
- Added per-user Inno Setup 6 installer with optional Windows startup registration.
- Added automated PowerShell build script, smoke test suite, app icon, and GitHub Actions release workflow.
