"""HID enumeration and explicit, identity-checked control."""
import hashlib
import importlib
import re
import time
from dataclasses import dataclass
from typing import Protocol

from .protocol import (
    VID, PID, REPORT_ID, REPORT_SIZE, RelayError, RelayState,
    channel_command, all_off_command, decode_status,
)


class Handle(Protocol):
    def open_path(self, path: bytes) -> None: ...
    def close(self) -> None: ...
    def get_feature_report(self, report_id: int, max_length: int) -> list[int]: ...
    def send_feature_report(self, data: bytes) -> int: ...


class Backend(Protocol):
    def enumerate(self, vendor_id: int, product_id: int) -> list[dict]: ...
    def device(self) -> Handle: ...


@dataclass(frozen=True)
class Candidate:
    path: bytes
    vendor_id: int
    product_id: int
    manufacturer: str
    product: str
    usb_serial: str
    channels: int | None

    @property
    def selector(self) -> str:
        # The selector identifies a current USB path, not a permanent serial number.
        return hashlib.sha256(self.path).hexdigest()[:16]

    def description(self) -> dict:
        return {
            "device": self.selector, "vid": f"{self.vendor_id:04X}",
            "pid": f"{self.product_id:04X}", "manufacturer": self.manufacturer,
            "product": self.product, "usb_serial": self.usb_serial,
            "channels": self.channels,
            "protocol": "DCTTech HID candidate" if self.channels else "unknown",
        }


def load_backend() -> Backend:
    try:
        hid = importlib.import_module("hid")
    except (ImportError, OSError) as exc:
        raise RelayError("HIDAPI unavailable. Run scripts/setup.ps1 or see docs/dependencies.md.") from exc
    if not callable(getattr(hid, "enumerate", None)) or not callable(getattr(hid, "device", None)):
        raise RelayError("Wrong 'hid' module. Install the pinned hidapi package, not the package named hid.")
    return hid


def discover(backend: Backend, *, all_hid: bool = False) -> list[Candidate]:
    devices = []
    for entry in backend.enumerate(0 if all_hid else VID, 0 if all_hid else PID):
        path = entry.get("path")
        if not isinstance(path, bytes) or not path:
            continue
        vid, pid = entry.get("vendor_id", 0), entry.get("product_id", 0)
        manufacturer = entry.get("manufacturer_string") or ""
        product = entry.get("product_string") or ""
        serial = entry.get("serial_number") or ""
        match = re.fullmatch(r"USBRelay([1248])", product, re.IGNORECASE)
        # 16C0:05DF is shared by unrelated HID devices: VID/PID alone is insufficient.
        known = (vid, pid) == (VID, PID) and match and manufacturer.casefold() in {
            "www.dcttech.com", "dcttech.com", "dcttech"
        }
        count = int(match.group(1)) if known and match else None
        devices.append(Candidate(path, vid, pid, manufacturer, product, serial, count))
    return sorted(devices, key=lambda device: device.selector)


def select(backend: Backend, selector: str) -> Candidate:
    matches = [d for d in discover(backend) if d.selector == selector]
    if len(matches) != 1:
        raise RelayError("Device missing or ambiguous. Run scan again and use its exact device selector.")
    if matches[0].channels is None:
        raise RelayError("Unknown HID identity; refusing to open or send commands.")
    return matches[0]


class Relay:
    """One explicitly selected board. Closing the handle does NOT change outputs."""

    def __init__(self, backend: Backend, selector: str):
        self.backend = backend
        self.candidate = select(backend, selector)
        self.count = self.candidate.channels
        if self.count is None:  # Defensive invariant.
            raise RelayError("Unknown board")
        self.handle = backend.device()
        self.identity: str | None = None
        self.opened = False

    def __enter__(self):
        try:
            self.handle.open_path(self.candidate.path)
            self.opened = True
            self.identity = self.status().board_id
            return self
        except BaseException:
            if self.opened:
                self.handle.close()
                self.opened = False
            raise

    def __exit__(self, *exc):
        if self.opened:
            self.opened = False
            self.handle.close()

    def status(self) -> RelayState:
        if not self.opened:
            raise RelayError("Relay handle is closed")
        report = bytes(self.handle.get_feature_report(REPORT_ID, REPORT_SIZE))
        state = decode_status(report, self.count)
        if self.identity is not None and state.board_id != self.identity:
            raise RelayError("Device identity changed. Stop and rescan.")
        return state

    def _apply(self, packet: bytes, expected: int, identity: str) -> RelayState:
        if self.identity != identity:
            raise RelayError("Board identifier does not match the explicitly supplied ID.")
        try:
            written = self.handle.send_feature_report(packet)
            if written != REPORT_SIZE:
                raise RelayError(f"Short HID write ({written}/{REPORT_SIZE})")
            # Read back; never resend a potentially executed command automatically.
            for _ in range(4):
                time.sleep(0.05)
                state = self.status()
                if state.mask == expected:
                    return state
        except (OSError, ValueError, RelayError) as exc:
            raise RelayError(f"Command outcome uncertain; inspect the board and read status: {exc}") from exc
        raise RelayError(f"Command not verified (expected mask {expected:02X}); inspect board and read status.")

    def set_channel(self, channel: int, energized: bool, identity: str) -> RelayState:
        packet = channel_command(channel, energized, self.count)
        before = self.status()
        bit = 1 << (channel - 1)
        expected = before.mask | bit if energized else before.mask & ~bit
        return self._apply(packet, expected, identity)

    def all_off(self, identity: str) -> RelayState:
        self.status()
        return self._apply(all_off_command(), 0, identity)
