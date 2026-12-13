# Rapoo Legacy HID Protocol Specification (131 PIDs)

Reverse-engineered from `RapooGameDev.exe` v1.6.29 (`VID 0x24AE`) and verified read-only against live hardware (`24AE:1205`).

## 1. USB / HID Transports (`VID 0x24AE`)

- **Linux (`/dev/hidraw*`)**: Scanned via `/sys/class/hidraw/hidraw*` (`HID_ID=24AE` + parsed `report_descriptor` Report IDs & Usage Page). Supports `HIDIOCSOUTPUT`/`HIDIOCGINPUT` (`0xBA`), `HIDIOCSFEATURE`/`HIDIOCGFEATURE` (`0x04`/`0x06`), and interrupt `write()`/`poll()+read()` (`0x04`).
- **Windows (`hid.dll` / `setupapi.dll`)**: Matches `VID 0x24AE` + `HidP_GetCaps` (`0xFF00/0x000E`, `0xFF1C/0x0092`, vendor pages) via `HidD_SetOutputReport`, `HidD_GetInputReport`, `HidD_SetFeature`, `HidD_GetFeature`, `WriteFile`, and `ReadFile`.

## 2. Protocol Architectures

### Architecture A — Nordic / Realtek `0xBA` (`NordicBaHsdm` & `NordicBaClassic`, 117 PIDs)
- **Frame**: 32B Report ID `0xBA`: `[0xBA, target(0xFF|0xA5|0xB0), cmd, len, addr32 LE, payload[0..23]]`; `rx[0]=0x01` Ready, `0x02` Busy.
- **Flash Map**:
  - `0x0600`: 15×4B / 14×4B / 11×4B button mapping table.
  - `0x0880`: `[0..2]` Polling rate bytes (Wireless=0, Classic4K=1, Wired=2), `[4]=LOD+1`, `[5]=MotionSync`.
  - `0x0888` / `0x08C8`: 7 × `uint16 LE` DPI X/Y stages (`raw` on HSDM; `dpi / 50` on Classic) + `[+14]=maxEnabledIdx`.
  - `0x0898`: `[0]=activeDpi`, `[1]=lightMode(0..5)`, `[2]=lightSpeedCode([10,8,6,4,2])`, `[3]=brightness-1(0..9)`.
  - `0x089C`: Power saving `[0]=lowBatteryPercent(5..100)`, `[1]=mode(0..3)`.
  - `0x08A0`: OLED display mode (`0,1,2,3,5,7,8,9`).
  - `0x08B8` / `0x08B9` / `0x08CA`: RGB zones 0..2 `[R, G, B, 0xFF]`.
  - `0x08C0..0x08C7`: Debounce down/up ms, sleep timeout min, inverted angle/ripple flags, sensor angle, glass mode.
  - `0x1000*(slot+1)`: Macros (`0..10`), 24B chunks.
  - `0x022000` (`139264`): 384B monochrome `64×48` OLED bitmap (SSD1306 6 vertical pages × 64 cols, written as 16×24B chunks).
- Classic devices send pre-write profile select `cmd=0xA1` before `0xA5` flash writes.

### Architecture B — WeiSheng & VT30 Wired Mice (`WeiSheng`, 8 PIDs)
- **Frame**: Two 64B Report ID `0x04` profile pages via interrupt write/read.
  - Read request: `[0x04, 0xA0, 0x01, 0x01, 0..]` -> read `page0` (64B) + `page1` (64B).
  - Write commit: set `page0[3] = 0x02`, `page1[3] = 0x02`, write `page0` -> read ACK, write `page1` -> read ACK.
- **Page 0**: `[7]=activeDpi`, `[8]=0x7F>>disabledCount`, `[10+3*i]=dpiCode`, `[33]=pollCode`, `[37]=lightMode`, `[41]=flag(127|0)`, `[42..44]=RGB`.
- **Page 1**: 5B button records (`0xB0..0xB6` mouse, `0xFC mod hid` keyboard, `0xF0..0xF3` macro, `0x90..0xA0` media).

### Architecture C — VT900S Wired Mouse (`Vt900s`, PID `0x4122`)
- **Read**: Output Report `[0x05, 0x83, 0x00]`, read Feature Report `0x06` (`+8` = 476B profile).
- **Write**: Output Report `[0x03, 0x00, 0x00, 0x02, 0x00, 0x00, 0x00]` + 476B profile + weighted checksum `sum(odd) + 3 * sum(even)` (`[479..480]`).
- **OLED (`128×32`)**: Output Report `[0x05, 0x80, 0x00, 0x04, 0x00, 0x00, 0x00]` + 512B×2 bitmap (`1031` bytes total).

### Architecture D — Mechanical Keyboards (`V700Keyboard` & `V500ProKeyboard`, 5 PIDs)
- **V700 (`0x405A`, `0x405B`, `0x4063`)**: 64B Feature Report `[0x04, cmd(0xA4|0xA5), len, addr16 LE, 0x00, flag, payload...]`. Backlight at `0xA081..0xA086`, Win-lock `0xA088`, key map `0xA100+` (`RX[0] == 1`).
- **V500PRO (`0x407A`, `0x407B`)**: 64B Feature Report `[0x04, 0x00, 0x00, cmd, offset16 LE, len, 0x00, payload...]`. Transaction: `0xB1` Unlock -> `0xB6` Write 24B chunks -> `0xB2` Commit.

## 3. Complete 131-PID Legacy Device Registry

| PID | Model Name | C++ Class | Kind | Protocol | Mode | Report ID | RGB | OLED |
|---|---|---|---|---|---|---|---|---|
| `0x1200` | VT9Air HSDM (Wireless) | `FDeviceVT9AirHSDM_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1202` | VT0PRO 4K (Wireless) | `QDeviceVT0PRO_4K_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1203` | VT0Mini 4K (Wireless) | `QDeviceVT0Mini_4K_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1204` | VT2PRO HSDM (Wireless) | `HDeviceVT2ProHSDM_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1205` | VT9PRO HSDM (Wireless) | `FDeviceVT9PROHSDM_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1207` | V20PRO 4K (Wireless) | `QDeviceV20PRO_4K_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1208` | VT0PRO Mini HSDM (Wireless) | `QDeviceVT0PRO_Mini_HSDM_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1209` | VT0PRO HSDM (Wireless) | `QDeviceVT0PRO_HSDM_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1210` | V200PRO 4K (Wireless) | `QDeviceV200PRO_4K_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1211` | VT9PRO 4K (Wireless) | `QDeviceVT9PRO_4K_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1212` | VT2PRO 4K (Wireless) | `QDeviceVT2PRO_4K_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1213` | V30PRO 4K (Wireless) | `QDeviceV30PRO_4K_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1214` | VT1PRO HSDM (Wireless) | `QDeviceVT1PRO_HSDM_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1215` | VT3PRO HSDM (Wireless) | `QDeviceVT3PRO_HSDM_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1216` | V200PRO HSDM (Wireless) | `FDeviceV200PROHSDM_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1217` | VT9Air HSDM (BCut | `FDeviceVT9AirHSDM_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1220` | VT2PRO HSDM (BCut | `FDeviceVT2ProHSDM_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1221` | VT9PRO HSDM (BCut | `FDeviceVT9PROHSDM_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1223` | V20PRO 4K (BCut | `FDeviceV20PRO_4K_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1224` | VT0Mini 4K (BCut | `FDeviceVT0Mini_4K_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1225` | VT0PRO 4K (BCut | `FDeviceVT0PRO_4K_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1226` | V200PRO 4K (BCut | `FDeviceV200PRO_4K_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1227` | VT9PRO 4K BCut (Wireless) | `FDeviceVT9PRO_4K_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1228` | VT2PRO 4K (BCut | `FDeviceVT2PRO_4K_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1229` | V30PRO 4K (BCut | `FDeviceV30PRO_4K_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1230` | VT1PRO HSDM (BCut | `FDeviceVT1PRO_HSDM_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1231` | VT3PRO HSDM (BCut | `FDeviceVT3PRO_HSDM_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1232` | V200PRO HSDM (BCut | `FDeviceV200PROHSDM_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1233` | VT1PRO MAX HSDM (Wireless) | `FDeviceVT1PROMaxHSDM_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1234` | VT1Air MAX HSDM (Wireless) | `FDeviceVT1AirMaxHSDM_Wireless` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1235` | VT1PRO MAX HSDM (BCut | `FDeviceVT1PROMaxHSDM_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1236` | VT1Air MAX HSDM (BCut | `FDeviceVT1AirMaxHSDM_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1244` | VT3PRO MAX HSDM (BCut | `FDeviceVT3PROMaxHSDM_Wireless_BCut` | Mouse | NordicBaHsdm | Wireless | `0xBA` | No | No |
| `0x1601` | VT9PRO (4K V2M Receiver) | `FDeviceVT9PRO_4K` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x1603` | V300PRO (4K Receiver) | `FDeviceV300PRO_4K` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x1607` | VT950PRO (4K Receiver) | `FDeviceVT950PRO_4K` | Mouse | NordicBaClassic | Wireless | `0xBA` | Yes | Yes |
| `0x1608` | VT960PRO (4K Receiver) | `FDeviceVT960PRO_4K` | Mouse | NordicBaClassic | Wireless | `0xBA` | Yes | Yes |
| `0x1609` | VT3S (4K Receiver) | `FDeviceVT3S_4K` | Mouse | NordicBaClassic | Wireless | `0xBA` | Yes | No |
| `0x1610` | VT9 (4K Receiver) | `FDeviceVT9_4K` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x1611` | VT9S (4K Receiver) | `FDeviceVT9S_4K` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x1612` | VT0 (4K Receiver) | `FDeviceVT0_4K` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x1615` | VT0Mini (4K Receiver) | `FDeviceVT0Mini_4K` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x1616` | VT9PRO Mini (4K Receiver) | `FDeviceVT9PROmini_4K` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x1618` | VT9Air Lite (4K Receiver) | `FDeviceVT9AirLite_4K` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x1844` | VT950S (Wireless) | `KDeviceVT950_Nordic_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | Yes | Yes |
| `0x1845` | VT960S (Wireless) | `FDeviceVT960_Nordic_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | Yes | Yes |
| `0x1846` | V30W (Wireless) | `FDeviceV30W_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | Yes | No |
| `0x1847` | VT350S (Wireless) | `FDeviceVT350S_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | Yes | No |
| `0x1848` | V300W (Wireless) | `FDeviceV300W_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | Yes | No |
| `0x1849` | VT9 (Wireless) | `FDeviceVT9_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x184A` | VT950PRO (Wireless) | `FDeviceVT950PRO_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | Yes | Yes |
| `0x184B` | VT960PRO (Wireless) | `FDeviceVT960PRO_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | Yes | Yes |
| `0x184C` | VT3S (Wireless) | `FDeviceVT3S_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | Yes | No |
| `0x184D` | V20W (Wireless) | `FDeviceV20W_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | Yes | No |
| `0x184E` | V200W (Wireless) | `FDeviceV200W_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | Yes | No |
| `0x184F` | V350W (Wireless) | `FDeviceV350W_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | Yes | No |
| `0x1850` | VT350PRO (Wireless) | `FDeviceVT350PRO_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | Yes | No |
| `0x1851` | VT9S (Wireless) | `FDeviceVT9S_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x1855` | VT0 (Wireless) | `FDeviceVT0_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x185A` | VT9PRO (Wireless 1K) | `FDeviceVT9PRO_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x185C` | V300PRO (Wireless) | `FDeviceV300PRO_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x1860` | VT0Mini (Wireless) | `FDeviceVT0Mini_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x1861` | VT9PRO Mini (Wireless) | `FDeviceVT9PROmini_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x1867` | VT9Air Lite (Wireless) | `FDeviceVT9AirLite_Wireless` | Mouse | NordicBaClassic | Wireless | `0xBA` | No | No |
| `0x405A` | V700DIY (Wired) | `FDeviceV700DIY` | Keyboard | V700Keyboard | Wired | `0x04` | Yes | No |
| `0x405B` | V700-8A (Wired) | `FDeviceV700_8a` | Keyboard | V700Keyboard | Wired | `0x04` | Yes | No |
| `0x4063` | V700-RGB (Wired) | `HKeyBoardV700_RGB` | Keyboard | V700Keyboard | Wired | `0x04` | Yes | No |
| `0x407A` | V500PRO (Wired) | `QDeviceV500PRO` | Keyboard | V500ProKeyboard | Wired | `0x04` | Yes | No |
| `0x407B` | V500PRO (Wireless) | `QDeviceV500PRO_Wireless` | Keyboard | V500ProKeyboard | Wireless | `0x04` | Yes | No |
| `0x4122` | VT900S (Wired) | `FDeviceVT900S` | Mouse | Vt900s | Wired | `0x05` | Yes | Yes |
| `0x413C` | VT950S (Wired) | `KDeviceVT950_Nordic` | Mouse | NordicBaClassic | Wired | `0xBA` | Yes | Yes |
| `0x413D` | VT960S (Wired) | `FDeviceVT960_Nordic` | Mouse | NordicBaClassic | Wired | `0xBA` | Yes | Yes |
| `0x413E` | V30W (Wired) | `FDeviceV30W` | Mouse | NordicBaClassic | Wired | `0xBA` | Yes | No |
| `0x413F` | VT350S (Wired) | `FDeviceVT350S` | Mouse | NordicBaClassic | Wired | `0xBA` | Yes | No |
| `0x4146` | VT9PRO Mini (Wired) | `FDeviceVT9PROmini` | Mouse | NordicBaClassic | Wired | `0xBA` | No | No |
| `0x4155` | VT9Air Lite (Wired) | `FDeviceVT9AirLite` | Mouse | NordicBaClassic | Wired | `0xBA` | No | No |
| `0x4167` | VT30_WeiSheng (Wired) | `HDeviceVT30` | Mouse | WeiSheng | Wired | `0x04` | Yes | No |
| `0x4177` | V28S_WeiSheng (Wired) | `HDeviceV28S_WeiSheng` | Mouse | WeiSheng | Wired | `0x04` | Yes | No |
| `0x417A` | VT30_LOW (Wired) | `HDeviceVT30_LOW` | Mouse | WeiSheng | Wired | `0x04` | Yes | No |
| `0x417B` | VT30_WeiSheng (Wired) | `HDeviceVT30_WeiSheng` | Mouse | WeiSheng | Wired | `0x04` | Yes | No |
| `0x4181` | V25S_WeiSheng (Wired) | `FDeviceV25S_WeiSheng` | Mouse | WeiSheng | Wired | `0x04` | Yes | No |
| `0x4184` | V22S (Wired) | `FDeviceV22S` | Mouse | WeiSheng | Wired | `0x04` | Yes | No |
| `0x4185` | V20S_WeiSheng (Wired) | `FDeviceV20S_WeiSheng` | Mouse | WeiSheng | Wired | `0x04` | Yes | No |
| `0x4186` | V28S_WeiSheng_New (Wired) | `HDeviceV28S_WeiSheng_New` | Mouse | WeiSheng | Wired | `0x04` | Yes | No |
| `0x418A` | VT9PRO (Wired) | `FDeviceVT9PRO` | Mouse | NordicBaClassic | Wired | `0xBA` | No | No |
| `0x418C` | V300PRO (Wired) | `FDeviceV300PRO` | Mouse | NordicBaClassic | Wired | `0xBA` | No | No |
| `0x4190` | V300W (Wired) | `FDeviceV300W` | Mouse | NordicBaClassic | Wired | `0xBA` | Yes | No |
| `0x4191` | VT9 (Wired) | `FDeviceVT9` | Mouse | NordicBaClassic | Wired | `0xBA` | No | No |
| `0x4192` | VT950PRO (Wired) | `FDeviceVT950PRO` | Mouse | NordicBaClassic | Wired | `0xBA` | Yes | Yes |
| `0x4193` | VT960PRO (Wired) | `FDeviceVT960PRO` | Mouse | NordicBaClassic | Wired | `0xBA` | Yes | Yes |
| `0x4194` | VT3S (Wired) | `FDeviceVT3S` | Mouse | NordicBaClassic | Wired | `0xBA` | Yes | No |
| `0x4195` | V20W (Wired) | `FDeviceV20W` | Mouse | NordicBaClassic | Wired | `0xBA` | Yes | No |
| `0x4196` | V200W (Wired) | `FDeviceV200W` | Mouse | NordicBaClassic | Wired | `0xBA` | Yes | No |
| `0x4197` | V350W (Wired) | `FDeviceV350W` | Mouse | NordicBaClassic | Wired | `0xBA` | Yes | No |
| `0x4198` | VT350PRO (Wired) | `FDeviceVT350PRO` | Mouse | NordicBaClassic | Wired | `0xBA` | Yes | No |
| `0x4199` | VT9S (Wired) | `FDeviceVT9S` | Mouse | NordicBaClassic | Wired | `0xBA` | No | No |
| `0x419E` | VT0 (Wired) | `FDeviceVT0` | Mouse | NordicBaClassic | Wired | `0xBA` | No | No |
| `0x419F` | VT0Mini (Wired) | `FDeviceVT0Mini` | Mouse | NordicBaClassic | Wired | `0xBA` | No | No |
| `0x4400` | VT9Air HSDM (Wired) | `FDeviceVT9AirHSDM` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4402` | VT0PRO 4K (Wired) | `QDeviceVT0PRO_4K` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4403` | VT0Mini 4K (Wired) | `QDeviceVT0Mini_4K` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4404` | VT2PRO HSDM (Wired) | `HDeviceVT2ProHSDM` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4405` | VT9PRO HSDM (Wired) | `FDeviceVT9PROHSDM` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4407` | V20PRO 4K (Wired) | `QDeviceV20PRO_4K` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4408` | VT0PRO Mini HSDM (Wired) | `QDeviceVT0PRO_Mini_HSDM` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4409` | VT0PRO HSDM (Wired) | `QDeviceVT0PRO_HSDM` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4410` | V200PRO 4K (Wired) | `QDeviceV200PRO_4K` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4411` | VT9PRO 4K (Wired) | `QDeviceVT9PRO_4K` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4412` | VT2PRO 4K (Wired) | `QDeviceVT2PRO_4K` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4413` | V30PRO 4K (Wired) | `QDeviceV30PRO_4K` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4414` | VT1PRO HSDM (Wired) | `QDeviceVT1PRO_HSDM` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4415` | VT3PRO HSDM (Wired) | `QDeviceVT3PRO_HSDM` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4416` | V200PRO HSDM (Wired) | `FDeviceV200PROHSDM` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4417` | VT9Air HSDM (BCut | `FDeviceVT9AirHSDM_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4420` | VT2PRO HSDM (BCut | `FDeviceVT2ProHSDM_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4421` | VT9PRO HSDM (BCut | `FDeviceVT9PROHSDM_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4423` | V20PRO 4K (BCut | `FDeviceV20PRO_4K_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4424` | VT0Mini 4K (BCut | `FDeviceVT0Mini_4K_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4425` | VT0PRO 4K (BCut | `FDeviceVT0PRO_4K_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4426` | V200PRO 4K (BCut | `FDeviceV200PRO_4K_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4427` | VT9PRO 4K BCut (Wired) | `FDeviceVT9PRO_4K_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4428` | VT2PRO 4K (BCut | `FDeviceVT2PRO_4K_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4429` | V30PRO 4K (BCut | `FDeviceV30PRO_4K_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4430` | VT1PRO HSDM (BCut | `FDeviceVT1PRO_HSDM_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4431` | VT3PRO HSDM (BCut | `FDeviceVT3PRO_HSDM_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4432` | V200PRO HSDM (BCut | `FDeviceV200PROHSDM_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4433` | VT1PRO MAX HSDM (Wired) | `FDeviceVT1PROMaxHSDM` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4434` | VT1Air MAX HSDM (Wired) | `FDeviceVT1AirMaxHSDM` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4435` | VT1PRO MAX HSDM (BCut | `FDeviceVT1PROMaxHSDM_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4436` | VT1Air MAX HSDM (BCut | `FDeviceVT1AirMaxHSDM_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
| `0x4444` | VT3PRO MAX HSDM (BCut | `FDeviceVT3PROMaxHSDM_BCut` | Mouse | NordicBaHsdm | Wired | `0xBA` | No | No |
