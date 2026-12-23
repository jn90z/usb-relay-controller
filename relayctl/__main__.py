"""Read-only discovery by default. Writes always require explicit authorization."""
import argparse
import json
import sys

from .protocol import RelayError
from .transport import discover, load_backend, Relay


def show_state(relay, state):
    print(json.dumps({
        **relay.candidate.description(),
        "board_id": state.board_id,
        "mask": f"0x{state.mask:02X}",
        "raw_status_report": state.raw_report.hex(" ").upper(),
        "states": {i: "ON" if on else "OFF"
                   for i, on in enumerate(state.channels(relay.count), start=1)},
        "verification": "reported firmware state; not physical contact feedback",
    }, indent=2))


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__)
    commands = parser.add_subparsers(dest="command", required=True)
    scan = commands.add_parser("scan", help="enumerate HID descriptors; no report writes")
    scan.add_argument("--all-hid", action="store_true", help="include unrelated HID descriptors; review before sharing")
    for name in ("status", "set", "all-off"):
        sub = commands.add_parser(name)
        sub.add_argument("--device", required=True, help="exact current device selector from scan")
        if name != "status":
            sub.add_argument("--board-id", required=True, help="five-character ID from status")
            sub.add_argument("--confirm-unloaded", required=True, action="store_true",
                             help="acknowledge disconnected loads and safe bench conditions")
        if name == "set":
            sub.add_argument("channel", type=int)
            sub.add_argument("state", choices=("on", "off"))
    args = parser.parse_args(argv)
    try:
        backend = load_backend()
        if args.command == "scan":
            print(json.dumps([d.description() for d in discover(backend, all_hid=args.all_hid)], indent=2))
            return 0
        with Relay(backend, args.device) as relay:
            if args.command == "status":
                state = relay.status()
            elif args.command == "set":
                state = relay.set_channel(args.channel, args.state == "on", args.board_id)
            else:
                state = relay.all_off(args.board_id)
            show_state(relay, state)
        return 0
    except (OSError, RelayError, ValueError) as exc:
        print(f"ERROR: {exc}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    raise SystemExit(main())
