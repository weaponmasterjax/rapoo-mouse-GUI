# Rapoo Legacy Configurator (`rapoo_mouse_legacy`)

Open-source, offline, cross-platform configuration utility covering **all 131 legacy Rapoo mice & mechanical keyboard PIDs** supported by `RapooGameDev.exe` v1.6.29 (**Linux-first** via native `hidraw`, with **Windows** HID support), built with **C# / .NET 8**, **Avalonia UI**, and **FluentAvalonia**.

Reverse-engineered directly from `RapooGameDev.exe` v1.6.29 with zero login, cloud, or telemetry bloat. All newer Rapoo Web Driver V2 devices remain cleanly separate—this project focuses 100% on the legacy hardware left behind by the web driver.

## Supported Hardware Architectures (`VID 0x24AE`, 131 PIDs)

1. **Nordic / Realtek `0xBA` HSDM / 4K / 8K Mice (66 PIDs)**
   - VT9PRO HSDM, VT9PRO 4K, VT9Air HSDM, VT0PRO / VT0Mini HSDM & 4K, VT2PRO HSDM & 4K, V20PRO 4K, V200PRO HSDM & 4K, V30PRO 4K, VT1PRO / VT1PRO Max / VT1Air Max HSDM (`50–45000 DPI`), VT3PRO / VT3PRO Max HSDM (`10–45000 DPI`), plus all `BCut` wired & wireless variants.
2. **Classic Nordic / V+ `0xBA` Mice (51 PIDs)**
   - VT9PRO / Mini (1K/4K V2M), VT9Air Lite, VT9 / VT9S, VT0 / VT0Mini, VT3S, VT350S / VT350PRO, VT950S / VT950PRO (RGB + 64×48 OLED), VT960S / VT960PRO (3-zone RGB + 64×48 OLED), V300PRO, V300W, V200W, V20W, V30W, V350W.
3. **WeiSheng & VT30 Wired Mice (8 PIDs)**
   - `VT30` (`0x4167`), `VT30_LOW` (`0x417A`), `V28S` (`0x4177`), `VT30_WeiSheng` (`0x417B`), `V25S` (`0x4181`), `V22S` (`0x4184`), `V20S` (`0x4185`), `V28S_New` (`0x4186`) — `2×64B` Report ID `0x04` page protocol + RGB.
4. **VT900S Wired OLED Mouse (1 PID)**
   - `VT900S` (`0x4122`) — 512B weighted-checksum profile, dual-zone RGB, 128×32 OLED display.
5. **Mechanical Keyboards (5 PIDs)**
   - `V700DIY` (`0x405A`), `V700-8A` (`0x405B`), `V700-RGB` (`0x4063`), `V500PRO Wired` (`0x407A`), `V500PRO Wireless` (`0x407B`) — Report ID `0x04` backlight effects, Win-key lock, and key remapping.

## Key Features

- **Live Telemetry & System Tray**: Battery %, Mouse FW, Dongle FW, Wired/Wireless connection indicator, protocol/capabilities readout.
- **Dynamic DPI Engine**: 7 stages tailored to each device's limits (`50–26000`, `50–45000`, `10–45000` dual-step, `200–6200` step `100`, or discrete optional DPI tables on `V200W/V20W/V30W/V350W/VT30_LOW`).
- **Button Customization & Left-Click Guard**: Supports all mouse button IDs (`Left..Back`, `Extra1/2`, `ScrollLeft/Right`, `DIY`), shortcuts, media controls, macros, and ensures one Left Click remains mapped.
- **Performance, Sensor & Power Saving**: Polling rates (`125–8000 Hz`), HSDM 8K toggle, fine LOD (`1.0–2.0 mm`), Motion Sync, Angle Snapping, Ripple Control, Sensor Angle, Glass Mode, Debounce, Sleep Timeout, and Low-Battery Power Saving policy (`HasPowerSaving`).
- **RGB Lighting Editor**: Effect modes, speed, brightness, and 1–3 independent RGB color zones with live preview swatch & hex input.
- **OLED Display Editor (`64×48` & `128×32`)**: Interactive monochrome pixel canvas (left-drag draw, right-drag erase, invert, clear), centered 5×7 bitmap ASCII text renderer, and OLED display mode selector.
- **Mechanical Keyboard Support**: Backlight customization, Win-Key Lock, and searchable 84/104-key remapping.
- **131-Model Catalog & Offline Preview Mode**: Browse all 131 legacy PIDs in **Tools** and preview any mouse/keyboard UI safely read-only even without hardware plugged in.
- **Macro Editor & Local Offline Profiles**: Recording + step editing + flash upload (`~/.config/rapoo-config/`).

## Linux Setup (Debian / Ubuntu / Arch)

### Option A: Build & Install Debian Package (`.deb`)

Build a self-contained Debian package (includes CLI launcher `/usr/bin/rapoo-legacy-config`, desktop entry, AppStream metadata, hicolor icons, manpage, and `uaccess` udev rules):

```bash
# Quick build into dist/rapoo-legacy-config_1.2.2-1_amd64.deb
./packaging/debian/build-deb.sh

# Or via standard Debian toolchain (outputs ../*.deb)
dpkg-buildpackage -b -uc -us
```

Install and run:

```bash
sudo apt install ./dist/rapoo-legacy-config_1.2.2-1_amd64.deb
rapoo-legacy-config --probe
rapoo-legacy-config
```

### Option B: Run from Source

1. Install udev rules for all `VID 0x24AE` devices:
   ```bash
   sudo cp debian/60-rapoo-legacy-config.rules /etc/udev/rules.d/
   sudo udevadm control --reload-rules && sudo udevadm trigger
   ```

2. Build & run ([.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)):
   ```bash
   # Read-only hardware probe
   dotnet run --project src/RapooConfig.App -c Release -- --probe

   # Launch FluentAvalonia desktop configurator
   dotnet run --project src/RapooConfig.App -c Release
   ```

3. Run unit tests:
   ```bash
   dotnet test RapooConfig.sln -c Release
   ```

## Windows Packaging (`.msix`) & Cross-Build

### Build `.msix` Natively on Windows (PowerShell)

```powershell
# Self-contained x64 MSIX + local self-signed certificate (.cer)
.\packaging\windows\build-msix.ps1 -SelfSign
```

To install a self-signed `.msix` locally on Windows (elevated PowerShell):

```powershell
Import-Certificate -FilePath .\dist\RapooLegacyConfig_1.2.2.0_x64.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
Add-AppxPackage .\dist\RapooLegacyConfig_1.2.2.0_x64.msix
```

### Cross-Build `.msix` on Linux / macOS

```bash
./packaging/windows/build-msix.sh
```

This generates and strictly verifies `dist/RapooLegacyConfig_1.2.2.0_x64.msix` (ZIP, `AppxManifest.xml`, `AppxBlockMap.xml` 64 KiB SHA-256 chunks, and `[Content_Types].xml`). Sign it on Windows before installation:

```powershell
.\packaging\windows\build-msix.ps1 -SignOnly .\dist\RapooLegacyConfig_1.2.2.0_x64.msix -SelfSign
```

Or build a standalone binary without packaging:

```powershell
dotnet build src\RapooConfig.App\RapooConfig.App.csproj -c Release -r win-x64 --no-self-contained
```

## Architecture

- `src/RapooConfig.Protocol`: Cross-platform HID transports (`LinuxHidrawTransport`, `WindowsHidTransport`), 131-PID `DeviceCatalog`, 6 protocol drivers (`NordicBaDriver`, `WeiShengDriver`, `Vt900sDriver`, `V700KeyboardDriver`, `V500ProKeyboardDriver`), OLED/Key/Macro codecs, and local JSON storage.
- `src/RapooConfig.App`: Avalonia 11 + FluentAvalonia 2 desktop application (`CommunityToolkit.Mvvm`).
- `tests/RapooConfig.Protocol.Tests`: xUnit tests verifying all 131 PIDs and wire packet serialization across all 4 architectures.
- `docs/PROTOCOL.md`: Complete reverse-engineered HID protocol & 131-PID registry reference.
