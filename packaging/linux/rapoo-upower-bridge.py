#!/usr/bin/env python3
"""Virtual UHID battery bridge exposing Rapoo peripheral battery levels to UPower (KDE & GNOME)."""

from __future__ import annotations

import json
import os
import select
import signal
import socket
import struct
import sys
import time
from pathlib import Path

UHID_DESTROY = 1
UHID_START = 2
UHID_STOP = 3
UHID_OPEN = 4
UHID_CLOSE = 5
UHID_GET_REPORT = 9
UHID_GET_REPORT_REPLY = 10
UHID_CREATE2 = 11
UHID_INPUT2 = 12
UHID_SET_REPORT = 13
UHID_SET_REPORT_REPLY = 14

UHID_DATA_MAX = 4096
UHID_EVENT_READ_SIZE = 4380
BUS_USB = 0x03
RAPOO_VID = 0x24AE
DEFAULT_SOCKET_PATH = "/run/rapoo-upower-bridge.sock"

MOUSE_REPORT_DESC = bytes([
    0x05, 0x01,  # Usage Page (Generic Desktop)
    0x09, 0x02,  # Usage (Mouse)
    0xA1, 0x01,  # Collection (Application)
    0x09, 0x01,  #   Usage (Pointer)
    0xA1, 0x00,  #   Collection (Physical)
    0x85, 0x01,  #     Report ID (1)
    0x05, 0x09,  #     Usage Page (Button)
    0x19, 0x01,  #     Usage Minimum (Button 1)
    0x29, 0x01,  #     Usage Maximum (Button 1)
    0x15, 0x00,  #     Logical Minimum (0)
    0x25, 0x01,  #     Logical Maximum (1)
    0x95, 0x01,  #     Report Count (1)
    0x75, 0x01,  #     Report Size (1)
    0x81, 0x02,  #     Input (Data, Var, Abs)
    0x95, 0x01,  #     Report Count (1)
    0x75, 0x07,  #     Report Size (7)
    0x81, 0x03,  #     Input (Const, Var, Abs)
    0x05, 0x01,  #     Usage Page (Generic Desktop)
    0x09, 0x30,  #     Usage (X)
    0x09, 0x31,  #     Usage (Y)
    0x15, 0x81,  #     Logical Minimum (-127)
    0x25, 0x7F,  #     Logical Maximum (127)
    0x75, 0x08,  #     Report Size (8)
    0x95, 0x02,  #     Report Count (2)
    0x81, 0x06,  #     Input (Data, Var, Rel)
    0xC0,        #   End Collection (Physical)
    0x85, 0x02,  #   Report ID (2)
    0x05, 0x06,  #   Usage Page (Generic Device Controls)
    0x09, 0x20,  #   Usage (Battery Strength)
    0x15, 0x00,  #   Logical Minimum (0)
    0x25, 0x64,  #   Logical Maximum (100)
    0x75, 0x08,  #   Report Size (8)
    0x95, 0x01,  #   Report Count (1)
    0x81, 0x02,  #   Input (Data, Var, Abs)
    0x05, 0x85,  #   Usage Page (Battery System)
    0x09, 0x44,  #   Usage (Charging)
    0x09, 0x45,  #   Usage (Discharging)
    0x15, 0x00,  #   Logical Minimum (0)
    0x25, 0x01,  #   Logical Maximum (1)
    0x75, 0x01,  #   Report Size (1)
    0x95, 0x02,  #   Report Count (2)
    0x81, 0x02,  #   Input (Data, Var, Abs)
    0x95, 0x01,  #   Report Count (1)
    0x75, 0x06,  #   Report Size (6)
    0x81, 0x03,  #   Input (Const, Var, Abs)
    0xC0,        # End Collection (Application)
])

KEYBOARD_REPORT_DESC = bytes([
    0x05, 0x01,  # Usage Page (Generic Desktop)
    0x09, 0x06,  # Usage (Keyboard)
    0xA1, 0x01,  # Collection (Application)
    0x85, 0x01,  #   Report ID (1)
    0x05, 0x07,  #   Usage Page (Keyboard/Keypad)
    0x19, 0xE0,  #   Usage Minimum (Left Control)
    0x29, 0xE7,  #   Usage Maximum (Right GUI)
    0x15, 0x00,  #   Logical Minimum (0)
    0x25, 0x01,  #   Logical Maximum (1)
    0x75, 0x01,  #   Report Size (1)
    0x95, 0x08,  #   Report Count (8)
    0x81, 0x02,  #   Input (Data, Var, Abs)
    0x95, 0x01,  #   Report Count (1)
    0x75, 0x08,  #   Report Size (8)
    0x15, 0x00,  #   Logical Minimum (0)
    0x25, 0x65,  #   Logical Maximum (101)
    0x19, 0x00,  #   Usage Minimum (0)
    0x29, 0x65,  #   Usage Maximum (101)
    0x81, 0x00,  #   Input (Data, Array)
    0x85, 0x02,  #   Report ID (2)
    0x05, 0x06,  #   Usage Page (Generic Device Controls)
    0x09, 0x20,  #   Usage (Battery Strength)
    0x15, 0x00,  #   Logical Minimum (0)
    0x25, 0x64,  #   Logical Maximum (100)
    0x75, 0x08,  #   Report Size (8)
    0x95, 0x01,  #   Report Count (1)
    0x81, 0x02,  #   Input (Data, Var, Abs)
    0x05, 0x85,  #   Usage Page (Battery System)
    0x09, 0x44,  #   Usage (Charging)
    0x09, 0x45,  #   Usage (Discharging)
    0x15, 0x00,  #   Logical Minimum (0)
    0x25, 0x01,  #   Logical Maximum (1)
    0x75, 0x01,  #   Report Size (1)
    0x95, 0x02,  #   Report Count (2)
    0x81, 0x02,  #   Input (Data, Var, Abs)
    0x95, 0x01,  #   Report Count (1)
    0x75, 0x06,  #   Report Size (6)
    0x81, 0x03,  #   Input (Const, Var, Abs)
    0xC0,        # End Collection (Application)
])


def _fixed_bytes(text: str, length: int) -> bytes:
    raw = text.encode("utf-8", errors="replace")[: length - 1]
    return raw.ljust(length, b"\x00")


class VirtualUhidBattery:
    def __init__(self, key: str, name: str, kind: str, vid: int, pid: int, battery: int, charging: bool = False) -> None:
        self.key = key
        self.name = name
        self.kind = kind
        self.vid = vid
        self.pid = pid
        self.battery = max(0, min(100, battery))
        self.charging = bool(charging)
        self.started = False
        self.fd = os.open("/dev/uhid", os.O_RDWR | os.O_NONBLOCK)

        rd = KEYBOARD_REPORT_DESC if kind.lower() == "keyboard" else MOUSE_REPORT_DESC
        phys = f"rapoo-legacy/{pid:04x}"
        uniq = f"rapoo-{vid:04x}-{pid:04x}"
        pkt = struct.pack(
            f"<I128s64s64sHHIIII{UHID_DATA_MAX}s",
            UHID_CREATE2,
            _fixed_bytes(name, 128),
            _fixed_bytes(phys, 64),
            _fixed_bytes(uniq, 64),
            len(rd),
            BUS_USB,
            vid,
            pid,
            1,
            0,
            rd.ljust(UHID_DATA_MAX, b"\x00"),
        )
        os.write(self.fd, pkt)

    def _battery_report(self) -> bytes:
        status_bits = 0x01 if self.charging else 0x02
        return bytes([0x02, self.battery, status_bits])

    def send_battery(self, battery: int, charging: bool = False) -> None:
        new_bat = max(0, min(100, battery))
        new_chg = bool(charging)
        if self.started and new_bat == self.battery and new_chg == self.charging:
            return
        self.battery = new_bat
        self.charging = new_chg
        if not self.started:
            return
        report = self._battery_report()
        pkt = struct.pack(f"<IH{UHID_DATA_MAX}s", UHID_INPUT2, len(report), report.ljust(UHID_DATA_MAX, b"\x00"))
        try:
            os.write(self.fd, pkt)
        except OSError:
            pass

    def _force_send_battery(self) -> None:
        if not self.started:
            return
        report = self._battery_report()
        pkt = struct.pack(f"<IH{UHID_DATA_MAX}s", UHID_INPUT2, len(report), report.ljust(UHID_DATA_MAX, b"\x00"))
        try:
            os.write(self.fd, pkt)
        except OSError:
            pass

    def handle_uhid_readable(self) -> None:
        while True:
            try:
                ev = os.read(self.fd, UHID_EVENT_READ_SIZE)
            except BlockingIOError:
                break
            except OSError:
                break
            if len(ev) < 4:
                break
            ev_type = struct.unpack_from("<I", ev, 0)[0]
            if ev_type == UHID_START:
                self.started = True
                self._force_send_battery()
            elif ev_type == UHID_STOP:
                self.started = False
            elif ev_type == UHID_GET_REPORT and len(ev) >= 10:
                req_id, rnum, rtype = struct.unpack_from("<IBB", ev, 4)
                if rnum == 2:
                    payload = self._battery_report()
                    err = 0
                elif rnum == 1:
                    payload = bytes([0x01, 0, 0, 0]) if self.kind.lower() != "keyboard" else bytes([0x01, 0, 0])
                    err = 0
                else:
                    payload = b""
                    err = 5  # EIO
                reply = struct.pack(
                    f"<IIHH{UHID_DATA_MAX}s",
                    UHID_GET_REPORT_REPLY,
                    req_id,
                    err,
                    len(payload),
                    payload.ljust(UHID_DATA_MAX, b"\x00"),
                )
                try:
                    os.write(self.fd, reply)
                except OSError:
                    pass
            elif ev_type == UHID_SET_REPORT and len(ev) >= 8:
                req_id = struct.unpack_from("<I", ev, 4)[0]
                reply = struct.pack("<IIH", UHID_SET_REPORT_REPLY, req_id, 0)
                try:
                    os.write(self.fd, reply)
                except OSError:
                    pass

    def close(self) -> None:
        if self.fd < 0:
            return
        try:
            os.write(self.fd, struct.pack("<I", UHID_DESTROY))
        except OSError:
            pass
        try:
            os.close(self.fd)
        except OSError:
            pass
        self.fd = -1


def acquire_listening_socket(sock_path: str) -> tuple[socket.socket, bool]:
    listen_fds = int(os.environ.get("LISTEN_FDS", "0"))
    listen_pid = int(os.environ.get("LISTEN_PID", "0"))
    if listen_fds >= 1 and listen_pid == os.getpid():
        srv = socket.fromfd(3, socket.AF_UNIX, socket.SOCK_STREAM)
        srv.setblocking(False)
        return srv, False

    p = Path(sock_path)
    p.parent.mkdir(parents=True, exist_ok=True)
    p.unlink(missing_ok=True)
    srv = socket.socket(socket.AF_UNIX, socket.SOCK_STREAM)
    srv.bind(sock_path)
    os.chmod(sock_path, 0o666)
    srv.listen(8)
    srv.setblocking(False)
    return srv, True


def main() -> int:
    sock_path = os.environ.get("RAPOO_UPOWER_SOCKET", DEFAULT_SOCKET_PATH)
    srv, owns_sock_path = acquire_listening_socket(sock_path)

    running = True
    devices: dict[str, VirtualUhidBattery] = {}
    clients: dict[int, tuple[socket.socket, bytearray]] = {}
    last_active_at = time.monotonic()

    def stop_handler(_signum: int, _frame: object) -> None:
        nonlocal running
        running = False

    signal.signal(signal.SIGTERM, stop_handler)
    signal.signal(signal.SIGINT, stop_handler)

    def clear_all_devices() -> None:
        for dev in list(devices.values()):
            dev.close()
        devices.clear()

    def process_message(msg: dict[str, object]) -> None:
        op = msg.get("op")
        if op == "clear":
            clear_all_devices()
            return
        if op != "update":
            return

        key = str(msg.get("key") or "default")
        name = str(msg.get("name") or "Rapoo Wireless Mouse").strip() or "Rapoo Wireless Mouse"
        kind = str(msg.get("kind") or "Mouse")
        vid = int(msg.get("vid") or RAPOO_VID)
        pid = int(msg.get("pid") or 0x1205)
        battery = int(msg.get("battery") if msg.get("battery") is not None else -1)
        charging = bool(msg.get("charging", False))

        if battery < 0:
            if key in devices:
                devices.pop(key).close()
            return

        existing = devices.get(key)
        if existing is not None and (existing.name != name or existing.kind != kind or existing.pid != pid):
            existing.close()
            existing = None
            devices.pop(key, None)

        if existing is None:
            for other_key in list(devices.keys()):
                if other_key != key:
                    devices.pop(other_key).close()
            devices[key] = VirtualUhidBattery(key, name, kind, vid, pid, battery, charging)
        else:
            existing.send_battery(battery, charging)

    try:
        while running:
            read_fds: list[int | socket.socket] = [srv]
            for csock, _ in clients.values():
                read_fds.append(csock)
            uhid_map = {dev.fd: dev for dev in devices.values() if dev.fd >= 0}
            read_fds.extend(uhid_map.keys())

            readable, _, _ = select.select(read_fds, [], [], 1.0)
            now = time.monotonic()

            for item in readable:
                if item is srv:
                    try:
                        csock, _ = srv.accept()
                        csock.setblocking(False)
                        clients[csock.fileno()] = (csock, bytearray())
                        last_active_at = now
                    except OSError:
                        pass
                elif isinstance(item, int) and item in uhid_map:
                    uhid_map[item].handle_uhid_readable()
                elif isinstance(item, socket.socket):
                    fd = item.fileno()
                    entry = clients.get(fd)
                    if entry is None:
                        continue
                    csock, buf = entry
                    try:
                        chunk = csock.recv(4096)
                    except OSError:
                        chunk = b""
                    if not chunk:
                        clients.pop(fd, None)
                        try:
                            csock.close()
                        except OSError:
                            pass
                        if not clients:
                            clear_all_devices()
                        continue

                    last_active_at = now
                    buf.extend(chunk)
                    while b"\n" in buf:
                        nl = buf.index(b"\n")
                        line = bytes(buf[:nl]).decode("utf-8", errors="replace").strip()
                        del buf[: nl + 1]
                        if not line:
                            continue
                        try:
                            payload = json.loads(line)
                            if isinstance(payload, dict):
                                process_message(payload)
                        except Exception:
                            pass

            # Socket-activated idle exit after all clients disconnect
            if not clients and not devices and (now - last_active_at) > 5.0 and not owns_sock_path:
                break
    finally:
        clear_all_devices()
        for csock, _ in list(clients.values()):
            try:
                csock.close()
            except OSError:
                pass
        try:
            srv.close()
        except OSError:
            pass
        if owns_sock_path:
            Path(sock_path).unlink(missing_ok=True)

    return 0


if __name__ == "__main__":
    sys.exit(main())
