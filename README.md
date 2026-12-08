<div align="center">

# scrcpy Wireless Launcher

**Zero-dependency Windows GUI launcher & tray monitor for [scrcpy](https://github.com/Genymobile/scrcpy)**  
Automatic USB-to-wireless (`tcpip 5555`) setup for **all Android devices**.

![Windows 10/11](https://img.shields.io/badge/Windows-10%20%2F%2011-0078D6?style=flat-square&logo=windows)
![.NET Framework 4.x](https://img.shields.io/badge/.NET%20Framework-4.x%20(Built--in)-512BD4?style=flat-square)
![Android](https://img.shields.io/badge/Android-All%20Devices-3DDC84?style=flat-square&logo=android&logoColor=white)

</div>

---

## Screenshots

<table>
  <tr>
    <td align="center" width="33%">
      <strong>1. Waiting for USB</strong><br/>
      <sub>Prompts when wireless isn't reachable</sub><br/><br/>
      <img src="docs/screenshots/1-waiting-usb.png" alt="Waiting for USB" width="260"/>
    </td>
    <td align="center" width="33%">
      <strong>2. USB Connected</strong><br/>
      <sub>Auto-configures Wi-Fi IP &amp; port 5555</sub><br/><br/>
      <img src="docs/screenshots/2-usb-connected.png" alt="USB Connected" width="260"/>
    </td>
    <td align="center" width="33%">
      <strong>3. Wireless Active</strong><br/>
      <sub>Unplug cable &amp; mirror wirelessly</sub><br/><br/>
      <img src="docs/screenshots/3-wireless-active.png" alt="Wireless Connected" width="260"/>
    </td>
  </tr>
</table>

<details>
<summary><strong>Expanded Settings View (click to preview)</strong></summary>
<br/>
<p align="center">
  <img src="docs/screenshots/4-settings.png" alt="Settings View" width="340"/>
</p>
</details>

---

## Quick Install (One Command)

Open **PowerShell** on Windows 10/11 and run:

```powershell
irm https://raw.githubusercontent.com/CGhost1908/scrcpy-wireless-launcher/master/install.ps1 | iex
```

What it does automatically:
- Downloads the latest Windows `scrcpy` + `adb` into `%LOCALAPPDATA%\Programs\scrcpy` (if not already present)
- Downloads and compiles `ScrcpyLauncher.exe` using Windows' built-in C# compiler (`csc.exe`)
- Creates **scrcpy Wireless** and **scrcpy Wireless Settings** in your Start Menu
- Adds **scrcpy Wireless Tray** (`--tray`) to Windows Startup and starts it immediately

---

## Features

- **Silent Auto-Connect:** Tries `adb mdns services`, then your saved `IP:Port`, then USB. If reachable, launches `scrcpy` immediately with no extra window.
- **Plug-and-Play USB-to-Wireless:** When wireless isn't active (e.g. after a phone reboot), plug in your USB cable—it automatically reads your phone's `wlan0` IP, runs `adb tcpip 5555`, saves `phone-config.ini`, and launches `scrcpy` wirelessly so you can unplug the cable right away.
- **Auto Device Naming:** On first connection, detects your phone's model/marketing name, lets you confirm or edit it, and renames your Start Menu shortcuts and `scrcpy` window title accordingly.
- **Structured Video/Audio Controls:** Configure Max Resolution (`-m`), Bitrate (`-b`), Max FPS (`--max-fps`), Video Codec (`h264`/`h265`/`av1`), Video/Audio Buffers, or restore **Defaults** in one click.
- **One-Click Wireless Toggle:** Switch cleanly between **Disconnect & Disable Wireless** (`adb usb`) and **Connect Wireless**.

---

## System Tray Monitor (`--tray`)

Runs quietly in the Windows system tray and updates in real time:

| Indicator | State |
| :--- | :--- |
| **Green** | Connected wirelessly (`IP:5555`) |
| **Blue** | Connected via USB cable |
| **Gray** | Disconnected |

- **Double-click** the tray icon to launch `scrcpy` (or open the USB prompt if disconnected).
- **Right-click** for `Status`, `Auto-connect on USB plug`, `Mirror Screen`, `Open Settings`, and `Exit`.

---

## Prerequisites & Device Notes

- **Windows 10 / 11** (.NET Framework 4.x is built into Windows — no extra SDK required)
- **USB Debugging** enabled on your Android phone:  
  `Settings → About phone → tap Build number 7 times` → `Settings → System → Developer options → USB debugging`
- **Xiaomi / HyperOS / MIUI:** Also enable **USB debugging (Security settings)** in Developer options to allow touch/keyboard control from PC.
- **Huawei / Oppo / Vivo / ColorOS:** If the phone isn't detected when plugged in, switch the USB mode from *Charging only* to **File Transfer (MTP)** or **PTP**.

---

## Manual Install

1. Download the latest Windows `.zip` from [scrcpy releases](https://github.com/Genymobile/scrcpy/releases) and extract it to a folder.
2. Copy `ScrcpyLauncher.cs`, `build.ps1`, and `nothing-phone-1.ico` into that folder.
3. Run `powershell -ExecutionPolicy Bypass -File .\build.ps1`.
4. Run `ScrcpyLauncher.exe` (or `--ui` for settings, `--tray` for tray monitor).

---

## Uninstall

To completely remove the launcher, `scrcpy`, and all Start Menu / Startup shortcuts:

```powershell
irm https://raw.githubusercontent.com/CGhost1908/scrcpy-wireless-launcher/master/uninstall.ps1 | iex
```
