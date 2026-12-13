# Rapoo VT9PRO Configurator (`rapoo_mouse_legacy`)

Open-source, offline, cross-platform configuration utility for the **Rapoo VT9PRO** gaming mouse family (**Linux-first** via native `hidraw`, with **Windows** HID support), built with **C# / .NET 8**, **Avalonia UI**, and **FluentAvalonia**.

Reverse-engineered directly from the official Windows `RapooGameDev.exe` (v1.6.29) without any login, cloud sync, or telemetry bloat.

## Supported Devices (`VID 0x24AE`)

| Model | Mode | PID | Max Polling Rate |
|---|---|---|---|
| VT9PRO HSDM | Wireless / Wired | `0x1205` / `0x4405` | 8000 Hz |
| VT9PRO 4K (HSDM) | Wireless / Wired | `0x1211` / `0x4411` | 8000 Hz |
| VT9PRO 4K BCut | Wireless / Wired | `0x1227` / `0x4427` | 8000 Hz |
| VT9PRO (Classic) | Wired / 1K / 4K V2M | `0x418A` / `0x185A` / `0x1601` | 1000 / 4000 Hz |
| VT9PRO Mini | Wired / 1K / 4K | `0x418C` / `0x185C` / `0x1603` | 1000 / 4000 Hz |

## Features

- **Live Telemetry & System Tray**: Battery %, Mouse FW, Dongle FW, Wired/Wireless connection indicator, configurable polling interval, tray tooltip.
- **DPI Stages**: 7 customizable stages (`50–26000 DPI`, step `50`), stage enable toggles, active stage selector, quick presets, independent X/Y axis DPI.
- **Button Customization**: Interactive Top & Bottom (DIY button) VT9PRO diagram + all 10 programmable buttons:
  - Mouse basic & gaming functions (Left, Right, Middle, Forward, Back, Sniper, Rapid Fire, DPI Cycle/+/−, Macro Switch, Receiver/Polling Switch, Scroll Up/Down, Disable)
  - Keyboard keys & modifier combos (interactive shortcut capture + presets)
  - Media & system shortcuts
  - Onboard macro slot assignment (`0..10`)
  - Left-click safety guard (prevents unbinding the last Left Click)
- **Performance & Sensor Tuning**:
  - Polling rate (`125 – 8000 Hz`) & HSDM 8K toggle
  - Lift-Off Distance (`1.0 mm – 2.0 mm`, 11 fine steps)
  - Motion Sync, Angle Snapping, Ripple Control, Sensor Angle (`-30°..+30°`), Glass Surface Mode
  - Key Press / Release Debounce (`1/2/4/8/16/24/32 ms`)
  - Wireless Sleep Timeout (`1–60 min`)
- **Macro Editor & Flash Upload**:
  - Local macro library (`~/.config/rapoo-config/macros/`)
  - Live keyboard & mouse event recorder (Real Delay / Fixed Delay / No Delay)
  - Step editor (Key, Mouse, Delay, Relative Move), repeat mode (Count / While Held / Toggle), compiled byte counter (`<= 2720 B`), direct upload to mouse flash slots `0..10`
- **Local Offline Profiles**: Create, apply, update, delete, import/export JSON (`~/.config/rapoo-config/profiles/`), and Factory Reset.
- **Wireless Pairing & Diagnostics**: 2.4G / 4K / HSDM receiver pairing wizard, read-only flash memory snapshot viewer, bilingual UI (**简体中文 / English**), System/Dark/Light Fluent theme.

## Linux Setup (Debian / Ubuntu / Arch)

1. Install udev rules so non-root users can access `/dev/hidraw*`:
   ```bash
   sudo cp udev/99-rapoo-mouse.rules /etc/udev/rules.d/
   sudo udevadm control --reload-rules && sudo udevadm trigger
   ```
   (Replug the USB receiver or mouse if it was already connected.)

2. Build & run (requires [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)):
   ```bash
   # Read-only hardware probe in terminal
   dotnet run --project src/RapooConfig.App -- --probe

   # Launch Fluent UI desktop configurator
   dotnet run --project src/RapooConfig.App -c Release
   ```

3. Run unit tests:
   ```bash
   dotnet test
   ```

## Windows Build

```powershell
dotnet build src\RapooConfig.App\RapooConfig.App.csproj -c Release -r win-x64 --no-self-contained
```

## Architecture

- `src/RapooConfig.Protocol`: Cross-platform HID transports (`LinuxHidrawTransport`, `WindowsHidTransport`), binary protocol codecs, device catalog, flash client, and local JSON repository.
- `src/RapooConfig.App`: Avalonia 11 + FluentAvalonia 2 desktop application (`CommunityToolkit.Mvvm`).
- `tests/RapooConfig.Protocol.Tests`: xUnit tests verifying flash parsing, key/macro codecs, and profile persistence.
- `docs/PROTOCOL.md`: Reverse-engineered HID packet and flash memory map reference.
