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

## Prerequisites

- **Windows 10 / 11** (.NET Framework 4.x is built into Windows — no extra SDK required)
- **scrcpy** (Windows release zip from [Genymobile/scrcpy releases](https://github.com/Genymobile/scrcpy/releases), which already includes `scrcpy.exe` and `adb.exe`)
- **USB Debugging** enabled on your phone:
  `Settings → About phone → tap Build number 7 times` → `Settings → System → Developer options → USB debugging`

## Installation

1. **Install scrcpy:**
   Download the latest Windows `.zip` from [scrcpy releases](https://github.com/Genymobile/scrcpy/releases) and extract it to a folder (for example, `%LOCALAPPDATA%\Programs\scrcpy`).

2. **Add the launcher files:**
   Clone or download this repository and copy `NothingPhoneLauncher.cs`, `build.ps1`, and `nothing-phone-1.ico` into your **scrcpy** folder (right next to `scrcpy.exe` and `adb.exe`).

3. **Build `NothingPhoneLauncher.exe`:**
   Open PowerShell in your `scrcpy` folder and run:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\build.ps1
   ```
   This compiles `NothingPhoneLauncher.exe` using Windows' built-in C# compiler (`csc.exe`).

4. **(Optional) Add Start Menu shortcuts:**
   - **Launcher:** Shortcut to `NothingPhoneLauncher.exe` (silent auto-connect; opens the USB prompt only if needed)
   - **Settings:** Shortcut to `NothingPhoneLauncher.exe --ui` (opens the settings UI directly)

## Usage

1. Run `NothingPhoneLauncher.exe`.
2. If your phone isn't reachable wirelessly yet, the window will ask you to plug in a USB cable.
3. Plug in the cable (and tap **Allow USB debugging** on your phone if prompted).
4. Wait a few seconds—wireless ADB (`5555`) will be enabled, `phone-config.ini` will be saved, and `scrcpy` will launch wirelessly. You can now unplug the cable.
5. Next time you launch `NothingPhoneLauncher.exe`, it will connect wirelessly right away until your phone is rebooted.
