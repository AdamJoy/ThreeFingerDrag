# ThreeFingerDrag

A lightweight Windows utility that enables macOS-style
three-finger dragging using a touchpad, making window
movement and drag-and-drop more intuitive and convenient.

## Features

- macOS-style three-finger dragging
- Multiple drag modes: Smooth, Direct, Balanced, and Legacy
- Adjustable drag speed, release delay, and movement threshold
- Soft Start for smoother drag initiation
- Device-specific X-axis movement correction
- System tray integration
- Automatic startup with Windows
- Automatic resume after sleep or unlock
- Performance monitoring and diagnostics

## System Requirements

- Windows 10 or Windows 11
- Compatible multi-touch touchpad
  (Windows Precision Touchpad recommended)
- Windows .NET Framework

## Before You Start

To avoid conflicts with Windows built-in touchpad gestures,
disable the default three-finger gestures before using
ThreeFingerDrag.

### Windows 11

1. Open Windows Settings.
2. Go to Bluetooth & devices > Touchpad.
3. Expand Three-finger gestures.
4. Set Swipes to Nothing.
5. Set Taps to Nothing.

### Windows 10

1. Open Windows Settings.
2. Go to Devices > Touchpad.
3. Find Three-finger gestures.
4. Set Swipes and Taps to Nothing.

## Installation

1. Go to the [Releases](../../releases) page.
2. Download ThreeFingerDrag.exe.
3. Place the executable in a permanent folder.
4. Run ThreeFingerDrag.exe.

No additional installation or manual compilation is required
when using the released executable.

## How to Use

1. Launch ThreeFingerDrag.exe.
2. Select your preferred drag mode.
3. Adjust the settings if necessary.
4. Enable drag.
5. Place three fingers on the touchpad and move them to drag.

Smooth mode is recommended as a starting point.

## Keyboard Shortcut

- Ctrl + Alt + F10: Emergency stop

## Important Notes

- Disable Windows built-in three-finger gestures before use.
- Avoid running other gesture management tools at the same time.
- Administrator privileges may be required to drag elevated
  application windows, such as Task Manager.
- Exit the previous version before upgrading.
- Keep the executable in a permanent location when enabling
  automatic startup.
- Touchpad compatibility and performance may vary by device.
- The executable is currently unsigned and may trigger
  Windows SmartScreen warnings.

## Troubleshooting

### Three-finger dragging does not work

- Check whether Windows three-finger gestures are disabled.
- Make sure Enable drag is activated.
- Check for conflicts with other gesture applications.
- Restart ThreeFingerDrag if necessary.

### Unable to drag administrator windows

Run ThreeFingerDrag as administrator if you need to
interact with elevated application windows.

### Dragging becomes less responsive over time

Use Save report to export a diagnostic report before
restarting the application.

### Reporting Issues

If you encounter any problems, please submit an issue
through the GitHub Issues page.

Include your Windows version, touchpad model, application
version, and diagnostic report if available.