import unittest
from unittest.mock import patch

from relayctl.protocol import (
    RelayError, decode_status, channel_command, all_off_command,
)
from relayctl.transport import Relay, discover, select
from relayctl.__main__ import main


def descriptor(path=b"board", **overrides):
    return dict({
        "path": path, "vendor_id": 0x16C0, "product_id": 0x05DF,
        "manufacturer_string": "www.dcttech.com", "product_string": "USBRelay8",
        "serial_number": None,
    }, **overrides)


class FakeHid:
    """Simulates feature reports without opening any physical device."""
    def __init__(self, entries=None):
        self.entries = [descriptor()] if entries is None else entries
        self.writes = []
        self.opened = False
        self.id = b"AB123"
        self.mask = 0
        self.stale = False
        self.short = False
        self.malformed = False
        self.reads = 0

    def enumerate(self, vid, pid):
        return [d for d in self.entries if not vid or
                (d["vendor_id"], d["product_id"]) == (vid, pid)]

    def device(self):
        return self

    def open_path(self, path):
        self.opened = True

    def close(self):
        self.opened = False

    def get_feature_report(self, report_id, max_length):
        self.reads += 1
        if self.malformed:
            return [1, 2, 3]
        return list(bytes([0]) + self.id + bytes([0, 0, self.mask]))

    def send_feature_report(self, data):
        self.writes.append(data)
        if self.short:
            return 3
        if not self.stale:
            _, opcode, channel, *_ = data
            if opcode == 0xFF:
                self.mask |= 1 << (channel - 1)
            elif opcode == 0xFD:
                self.mask &= ~(1 << (channel - 1))
            elif opcode == 0xFC:
                self.mask = 0
        return len(data)


class ProtocolTests(unittest.TestCase):
    def test_frames(self):
        self.assertEqual(channel_command(8, True, 8), bytes.fromhex("00 FF 08 00 00 00 00 00 00"))
        self.assertEqual(channel_command(1, False, 8), bytes.fromhex("00 FD 01 00 00 00 00 00 00"))
        self.assertEqual(all_off_command(), bytes.fromhex("00 FC 00 00 00 00 00 00 00"))

    def test_states(self):
        status = decode_status(b"\x00AB123\x00\x00\x81", 8)
        self.assertEqual(status.board_id, "AB123")
        self.assertEqual(status.channels(8), (True, False, False, False, False, False, False, True))

    def test_invalid_reports(self):
        for report, count in [
            (b"", 8), (b"\x01AB123\x00\x00\x00", 8),
            (b"\x00\x00B123\x00\x00\x00", 8), (b"\x00AB123\x00\x00\x80", 4),
        ]:
            with self.subTest(report=report), self.assertRaises(RelayError):
                decode_status(report, count)

    def test_invalid_channels(self):
        for channel in (0, 9, -1, 1.2, True, "1"):
            with self.subTest(channel=channel), self.assertRaises(ValueError):
                channel_command(channel, True, 8)


class TransportTests(unittest.TestCase):
    def setUp(self):
        self.hid = FakeHid()
        self.selector = discover(self.hid)[0].selector
        sleep = patch("relayctl.transport.time.sleep")
        sleep.start()
        self.addCleanup(sleep.stop)

    def test_read_only_discovery(self):
        candidates = discover(self.hid)
        self.assertEqual(candidates[0].channels, 8)
        self.assertFalse(self.hid.opened)
        self.assertEqual(self.hid.reads, 0)
        self.assertEqual(self.hid.writes, [])

    def test_shared_vid_pid_not_enough(self):
        fake = FakeHid([descriptor(product_string="Keyboard"), descriptor(path=b"other", manufacturer_string="Other")])
        for device in discover(fake):
            self.assertIsNone(device.channels)
            with self.assertRaises(RelayError):
                select(fake, device.selector)
        self.assertFalse(fake.opened)

    def test_ambiguous_device_selection(self):
        fake = FakeHid([descriptor(), descriptor()])
        with self.assertRaises(RelayError):
            select(fake, self.selector)

    def test_missing_device(self):
        with self.assertRaises(RelayError):
            select(self.hid, "does-not-exist")

    def test_status_and_close_do_not_write(self):
        with Relay(self.hid, self.selector) as relay:
            state = relay.status()
            self.assertEqual(state.board_id, "AB123")
        self.assertEqual(self.hid.writes, [])
        self.assertFalse(self.hid.opened)

    def test_write_and_preserve_unrelated_channels(self):
        with Relay(self.hid, self.selector) as relay:
            self.assertEqual(relay.set_channel(8, True, "AB123").mask, 128)
            self.assertEqual(relay.set_channel(1, True, "AB123").mask, 129)
            self.assertEqual(relay.set_channel(8, False, "AB123").mask, 1)
            self.assertEqual(relay.all_off("AB123").mask, 0)

    def test_wrong_id_rejects_write(self):
        with Relay(self.hid, self.selector) as relay:
            with self.assertRaises(RelayError):
                relay.set_channel(1, True, "WRONG")
        self.assertEqual(self.hid.writes, [])

    def test_identity_change_rejects_write(self):
        with Relay(self.hid, self.selector) as relay:
            self.hid.id = b"NEWID"
            with self.assertRaises(RelayError):
                relay.all_off("AB123")
        self.assertEqual(self.hid.writes, [])

    def test_malformed_initial_report_closes_handle(self):
        self.hid.malformed = True
        with self.assertRaises(RelayError):
            with Relay(self.hid, self.selector):
                self.fail("Invalid report must block access")
        self.assertFalse(self.hid.opened)
        self.assertEqual(self.hid.writes, [])

    def test_short_write_not_repeated(self):
        self.hid.short = True
        with Relay(self.hid, self.selector) as relay:
            with self.assertRaisesRegex(RelayError, "uncertain"):
                relay.set_channel(1, True, "AB123")
        self.assertEqual(len(self.hid.writes), 1)

    def test_stale_readback_not_repeated(self):
        self.hid.stale = True
        with Relay(self.hid, self.selector) as relay:
            with self.assertRaisesRegex(RelayError, "not verified"):
                relay.set_channel(1, True, "AB123")
        self.assertEqual(len(self.hid.writes), 1)

    def test_cli_requires_confirmation(self):
        with patch("relayctl.__main__.load_backend") as backend, patch("sys.stderr"):
            with self.assertRaises(SystemExit):
                main(["set", "--device", self.selector, "--board-id", "AB123", "1", "on"])
        backend.assert_not_called()


if __name__ == "__main__":
    unittest.main()
