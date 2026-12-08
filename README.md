# Nothing Phone (1) — scrcpy Wireless Launcher

A lightweight, zero-dependency Windows GUI launcher for [scrcpy](https://github.com/Genymobile/scrcpy) tailored for the **Nothing Phone (1)**.

Instead of silently failing when wireless ADB isn't connected (e.g. after a phone reboot or port change), it opens a clean dark-mode prompt asking you to plug in a USB cable—then automatically enables wireless ADB (`tcpip 5555`), detects your phone's Wi-Fi IP, saves it, and launches `scrcpy` wirelessly so you can unplug the cable right away.

## Features

- **Silent auto-connect:** Tries `adb mdns services`, then your saved `IP:Port`, then USB. If connected, launches `scrcpy` immediately with no window.
- **Plug-and-play USB fallback:** When wireless isn't available, displays an animated Nothing Phone (1) + USB-C prompt and polls for USB every 1.5s.
- **Automatic wireless setup:** As soon as you plug in a USB cable (with USB Debugging enabled), it:
  1. Reads the phone's `wlan0` Wi-Fi IP
  2. Runs `adb tcpip 5555`
  3. Saves `IP` and `PORT=5555` to `phone-config.ini`
  4. Connects wirelessly and launches `scrcpy` so you can unplug the cable
- **Manual controls (collapsible):** Expand **Manual IP / Port Settings** for mDNS scanning, Android 11+ wireless pairing (`adb pair`), custom `scrcpy` arguments, **Pin 5555**, and **Disconnect & Disable Wireless (`adb usb`)**.

## Requirements

- Windows 10 / 11 (.NET Framework 4.x built-in — no extra runtime or SDK needed)
- `scrcpy.exe` and `adb.exe` in the same folder as `NothingPhoneLauncher.exe`
- **USB Debugging** enabled on your phone (`Settings → System → Developer options → USB debugging`)

## Build & Setup

1. Copy `NothingPhoneLauncher.cs`, `build.ps1`, and `nothing-phone-1.ico` into your `scrcpy` folder.
2. Run:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1
   ```
3. Run `NothingPhoneLauncher.exe` (or pass `--ui` to open settings directly).
