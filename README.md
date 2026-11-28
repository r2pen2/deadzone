# Dead Zone

A small Windows tray app for when one monitor physically overlaps another. It hides a strip along one edge of a
monitor so that strip behaves as if it isn't there:

- a black bar covers the strip
- the cursor jumps straight over it to the next monitor
- maximize and snap stop at the visible edge
- windows dragged or opened into the strip are pushed back out
- the taskbar on that monitor is narrowed to the visible part
- optionally, the cursor crosses to the neighboring monitor proportionally instead of pixel-for-pixel, so a
  1080p screen next to a 1440p one lines up along the whole edge, not only at one end

Graphics drivers can shrink a monitor's desktop, but they center the image. Dead Zone lets you hide any one edge,
so the image can sit flush left, right, top or bottom.

## Install

Download `DeadZone.exe` from the [latest release](../../releases/latest) and run it. It needs no installer and no
admin rights, and runs on Windows 10 and 11 (it uses the .NET Framework 4.8 that ships with Windows). Windows
SmartScreen may warn the first time because the exe isn't signed; choose **More info → Run anyway**.

## Use

- **Left-click the tray icon** for the quick panel: `−` / `+` change the hidden width by 1 px (hold Shift for
  10 px, hold the button to repeat), or type a number. Changes preview as a red outline and apply on their own
  half a second after you stop.
- **Right-click** for Settings, Enabled, Start with Windows and Exit.
- **Settings** picks the monitor, the hidden edge (which sets the alignment) and which features are on.

Settings are stored in `%APPDATA%\DeadZone\settings.ini`.

## Limits

- True full-screen games and videos on that monitor still use the whole panel; only the graphics driver could
  stop that.
- Windows running as administrator can't be moved by a normal app, so they aren't pushed out of the strip.
- If the app is killed (rather than exited from the tray), the shrunk maximize area and taskbar stay until the next
  display change or sign-out. `DeadZone.exe --exit` quits a running copy cleanly.

## Build

```powershell
.\build.ps1                 # builds DeadZone.exe with the C# compiler built into Windows
.\build.ps1 -Version 1.2.0  # stamps a version
```

The whole app is one file, [src/DeadZone.cs](src/DeadZone.cs).

## Release

Push a version tag and the [release workflow](.github/workflows/release.yml) builds the exe and publishes it:

```powershell
git tag v1.0.0
git push origin v1.0.0
```

A tag with a hyphen (`v1.1.0-beta.1`) is published as a pre-release.
