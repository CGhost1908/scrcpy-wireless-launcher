# scrcpy Wireless Launcher

A lightweight, zero-dependency Windows GUI launcher for [scrcpy](https://github.com/Genymobile/scrcpy) compatible with **all Android devices** (Pixel, Samsung, Xiaomi, Nothing, OnePlus, etc.).

Instead of silently failing when wireless ADB isn't connected (e.g. after a phone reboot or port change), it opens a clean dark-mode prompt asking you to plug in a USB cable—then automatically enables wireless ADB (`tcpip 5555`), detects your phone's Wi-Fi IP, saves it, and launches `scrcpy` wirelessly so you can unplug the cable right away.

## Quick Install (One Command)

Open **PowerShell** on Windows 10/11 and run:

```powershell
irm https://raw.githubusercontent.com/CGhost1908/scrcpy-wireless-launcher/master/install.ps1 | iex
```

This automatically:
- Downloads the latest `scrcpy` + `adb` (if not already installed) into `%LOCALAPPDATA%\Programs\scrcpy`
- Downloads and compiles `ScrcpyLauncher.exe` using Windows' built-in C# compiler
- Creates **scrcpy Wireless** and **scrcpy Wireless Settings** shortcuts in your Start Menu, plus a **scrcpy Wireless Tray** startup shortcut (`--tray`) showing live status: **Green** (wireless), **Blue** (USB), **Gray** (disconnected)

## Features

- **Silent auto-connect:** Tries `adb mdns services`, then your saved `IP:Port`, then USB. If connected, launches `scrcpy` immediately with no window.
- **Plug-and-play USB fallback:** When wireless isn't available, displays an animated phone + USB-C prompt and polls for USB every 1.5s.
- **Automatic wireless setup:** As soon as you plug in a USB cable (with USB Debugging enabled), it:
  1. Reads the phone's Wi-Fi IP (`wlan0`)
  2. Runs `adb tcpip 5555`
  3. Saves `IP` and `PORT=5555` to `phone-config.ini`
  4. Connects wirelessly and launches `scrcpy` so you can unplug the cable
- **Manual controls (collapsible):** Expand **Manual IP / Port Settings** for mDNS scanning, Android 11+ wireless pairing (`adb pair`), custom `scrcpy` arguments, **Pin 5555**, and **Disconnect & Disable Wireless (`adb usb`)**.

## Prerequisites & Device Notes

- **Windows 10 / 11** (.NET Framework 4.x is built into Windows — no extra SDK required)
- **USB Debugging** enabled on your Android phone:
  `Settings → About phone → tap Build number 7 times` → `Settings → System → Developer options → USB debugging`
- **Xiaomi / HyperOS / MIUI:** Also enable **USB debugging (Security settings)** in Developer options to allow touch/keyboard control from PC.
- **Huawei / Oppo / Vivo / ColorOS:** If the phone isn't detected when plugged in, switch the USB mode from *Charging only* to **File Transfer (MTP)** or **PTP**.

## Usage

1. Open **scrcpy Wireless** from the Start Menu.
2. If your phone isn't reachable wirelessly yet, the window will ask you to plug in a USB cable.
3. Plug in the cable (and tap **Allow USB debugging** on your phone if prompted).
4. Wait a few seconds—wireless ADB (`5555`) will be enabled, `phone-config.ini` will be saved, and `scrcpy` will launch wirelessly. You can now unplug the cable.
5. Next time you launch **scrcpy Wireless**, it will connect wirelessly right away until your phone is rebooted.

## Manual Install

If you prefer to set it up manually:
1. Download the latest Windows `.zip` from [scrcpy releases](https://github.com/Genymobile/scrcpy/releases) and extract it to a folder.
2. Copy `ScrcpyLauncher.cs`, `build.ps1`, and `nothing-phone-1.ico` into that folder.
3. Run `powershell -ExecutionPolicy Bypass -File .\build.ps1`.
4. Run `ScrcpyLauncher.exe` (or `ScrcpyLauncher.exe --ui` for settings).
