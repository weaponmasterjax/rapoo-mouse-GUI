# Rapoo VT9PRO Family HID Protocol Specification

Reverse-engineered from `RapooGameDev.exe` v1.6.29 and verified against live hardware (`24AE:1205`).

## 1. USB / HID Interface

- **Vendor ID**: `0x24AE` (9390)
- **Vendor HID Interface**: Usage Page `0xFF00`, Usage `0x0E`, Report ID `0xBA`, Report Length `32` bytes (1 byte Report ID + 31 byte payload).
- **Linux**: Enumerate `/sys/class/hidraw/hidraw*`, match `HID_ID` (`24AE`) and `report_descriptor` containing `0x85 0xBA` (`Report ID 0xBA`).
  - Send Output Report: `ioctl(fd, HIDIOCSOUTPUT(32), txBuf)` (`0xC020480B`)
  - Read Input Report: `rxBuf[0] = 0xBA; ioctl(fd, HIDIOCGINPUT(32), rxBuf)` (`0xC020480A`)
- **Windows**: `HidD_SetOutputReport` / `HidD_GetInputReport` on the `UsagePage == 0xFF00 && Usage == 0x0E` handle.

### Supported VID/PID Registry (`0x24AE`)

| Model | Mode | PID | Target (`pkt[1]`) | Poll Byte Addr | Max Poll Rate | Notes |
|---|---|---|---|---|---|---|
| VT9PRO HSDM | Wireless | `0x1205` (4613) | `0xA5` | `0x0880` | 8000 Hz | `isHSDM=true` |
| VT9PRO HSDM | Wired | `0x4405` (17413) | `0xFF` | `0x0882` | 8000 Hz | `isHSDM=true` |
| VT9PRO 4K (HSDM) | Wireless | `0x1211` (4625) | `0xA5` | `0x0880` | 8000 Hz | `isHSDM=true` |
| VT9PRO 4K (HSDM) | Wired | `0x4411` (17425) | `0xFF` | `0x0882` | 8000 Hz | `isHSDM=true` |
| VT9PRO 4K BCut | Wireless | `0x1227` (4647) | `0xA5` | `0x0880` | 8000 Hz | `isHSDM=true` |
| VT9PRO 4K BCut | Wired | `0x4427` (17447) | `0xFF` | `0x0882` | 8000 Hz | `isHSDM=true` |
| VT9PRO (Classic) | Wired | `0x418A` (16778) | `0xFF` | `0x0882` (FW>=213) / `0x0880` | 1000 Hz | 2-step or 11-step LOD |
| VT9PRO (Classic) | Wireless 1K | `0x185A` (6234) | `0xA5` | `0x0880` | 1000 Hz | |
| VT9PRO (Classic) | 4K V2M Dongle | `0x1601` (5633) | `0xA5` | `0x0881` | 4000 Hz | `is4K=true` |

## 2. Command & Response Framing

### TX Packet (32 bytes)
| Offset | Field | Description |
|---|---|---|
| `0` | `ReportId` | Always `0xBA` |
| `1` | `Target` | `0xFF` (wired mouse), `0xA5` (wireless mouse via dongle), `0xB0` (dongle direct), `0xA0`/`0xA1`/`0xA7` (pairing) |
| `2` | `Command` | `0xA2` Battery, `0xA3` Mouse FW, `0xA4` Read Flash, `0xA5` Write Flash |
| `3` | `Length` | Data length (`4..24` for flash read/write; `0` for status commands) |
| `4..7` | `Address` | `uint32 LE` flash address |
| `8..31` | `Payload` | Up to 24 bytes of write data (for `0xA5`) |

### RX Response (32 bytes)
- `rx[0]` = status: `0x01` = Ready/OK, `0x02` = Busy (retry after 50ms), `0x00` = Idle.
- For `0xA2` (Battery): `rx[1]` = battery percentage (`0..100`).
- For `0xA3` (Mouse FW): `v = rx[1]`; if `125 <= v < 200`, `version = v + 97`.
- For `0xB0` (Dongle FW): `v = rx[1]`; if `112 <= v < 200`, `version = v + 101`.
- For `0xA4` (Read Flash): payload data starts at **`rx[4]`** (`rx[4 .. 4+len-1]`).

## 3. Flash Memory Map

| Address | Size | Contents |
|---|---|---|
| `0x0600` | 60 B | 15 × 4-byte key binding slots (read as `0x0600` (24B), `0x0618` (24B), `0x0630` (12B)) |
| `0x0880` | 4 B | `0x0880` Wireless Poll Rate, `0x0881` HSDM 8K Toggle (or Classic 4K Poll Rate), `0x0882` Wired Poll Rate |
| `0x0884` | 4 B | `0x0884` LOD (`lodLevel + 1`, `1..11` for 1.0–2.0mm), `0x0885` Motion Sync (`0`/`1`) |
| `0x0888` | 16 B | DPI X Stages: 7 × `uint16 LE` + `maxEnabledIdx` (`0..6`) at `+14` + `0x00` at `+15` |
| `0x0898` | 4 B | `0x0898` Active DPI Stage Index (`0..6`) |
| `0x08C0` | 4 B | `0x08C0` KeyDown Debounce ms, `0x08C1` KeyUp Debounce ms, `0x08C2` Sleep (min), `0x08C3` Inverted Flags (`bit0=!angleSnapping`, `bit1=!rippleControl`) |
| `0x08C4` | 4 B | `0x08C4` Sensor Angle (`sbyte`, `-30..+30`), `0x08C5` Glass Mode (`0`/`1`) |
| `0x08C8` | 16 B | DPI Y Stages: same 16-byte layout as `0x0888` |
| `0x1000*(slot+1)` | <= 2720 B | Macro slots `0..10`, written in 24-byte `0xA5` chunks with 10ms inter-chunk delay |

### Polling Rate Byte Encoding
- `0x08` = 125 Hz, `0x04` = 250 Hz, `0x02` = 500 Hz, `0x01` (or `0x88`) = 1000 Hz, `0x84` = 2000 Hz, `0x82` = 4000 Hz, `0x81` = 8000 Hz.

### Button Binding Slot Mapping (`0x0600 + slot * 4`)
`0`=Left(`key=0`), `1`=Middle(`key=2`), `2`=Right(`key=1`), `3`=DPI+(`key=5`), `4`=DPI-(`key=6`), `5`=Forward(`key=7`), `6`=Back(`key=8`), `7`=Unused(`-1`), `8`=Extra(`key=10`), `9`=ScrollUp(`key=11`), `10`=ScrollDown(`key=12`), `11`=Extra(`142`), `12`=Extra(`143`), `13`=BottomDIY(`key=13`), `14`=Extra(`key=9`).
