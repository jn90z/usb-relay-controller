"""DCTTech-compatible HID framing (candidate protocol, hardware unverified).

References and byte layout are documented in docs/protocol.md.
This module is deliberately independent of HIDAPI and the operating system.
"""
from dataclasses import dataclass

VID = 0x16C0
PID = 0x05DF
REPORT_ID = 0
REPORT_SIZE = 9
SUPPORTED_CHANNELS = (1, 2, 4, 8)


class RelayError(RuntimeError):
    """Communication, identity, or verification failure."""


@dataclass(frozen=True)
class RelayState:
    board_id: str
    mask: int
    raw_report: bytes

    def channels(self, count: int) -> tuple[bool, ...]:
        return tuple(bool(self.mask & (1 << i)) for i in range(count))


def decode_status(report: bytes, count: int) -> RelayState:
    """Accept only the documented Windows HIDAPI nine-byte layout."""
    if count not in SUPPORTED_CHANNELS:
        raise RelayError("Unsupported channel count")
    if len(report) != REPORT_SIZE or report[0] != REPORT_ID:
        raise RelayError(f"Unexpected status report: {report.hex(' ')}")
    identity = report[1:6]
    if any(not 0x21 <= value <= 0x7E for value in identity):
        raise RelayError(f"Unexpected board identifier: {identity.hex(' ')}")
    mask = report[8]
    if mask & ~((1 << count) - 1):
        raise RelayError(f"Status has bits outside the advertised channel count: {mask:02X}")
    return RelayState(identity.decode("ascii"), mask, report)


def channel_command(channel: int, energized: bool, count: int) -> bytes:
    if count not in SUPPORTED_CHANNELS or type(channel) is not int or not 1 <= channel <= count:
        raise ValueError(f"Channel must be an integer from 1 to {count}")
    if type(energized) is not bool:
        raise ValueError("Relay state must be a boolean")
    return bytes((REPORT_ID, 0xFF if energized else 0xFD, channel)) + bytes(6)


def all_off_command() -> bytes:
    return bytes((REPORT_ID, 0xFC)) + bytes(7)
