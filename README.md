# USB Relay Controller

Windows-first identification and control tools for generic USB relay modules. Initial target: the 12 V, 8-channel Shanbor board sold as ASIN B08KF31MCD. The DCTTech HID protocol is a **candidate**, not a confirmed identification of that hardware.

## Start here — identify the board

Disconnect all loads from relay terminals before connecting the board. Use the external power supply specified on the physical board; USB may not power its coils. Do not connect mains or a production fixture during development. The firmware may retain relay state after USB disconnect, power interruptions, or process exit. Software OFF is not a safety interlock.

No Python, driver installation, or elevation is needed for the first test. From the project root in Windows PowerShell:

```powershell
.\scripts\identify-usb.ps1
```

Follow the prompts to compare USB devices before/after connecting the relay. Capture the resulting JSON. It lists the PnP instance ID, hardware IDs, class, driver service, provider, version and problem code. If policy prevents scripts, do not change corporate security settings; use Device Manager > Properties > Details > Hardware Ids instead.

Expected **candidate** identifiers: VID `16C0`, PID `05DF`, manufacturer `www.dcttech.com`, product `USBRelay8`. The VID/PID pair is shared by other devices, so this tool refuses to control unknown identities.

## Setup

If the board is recognized as standard USB HID, Windows already supplies the USB HID class driver. No vendor DLL or driver installer is needed. Use 64-bit CPython 3.12 (per-user installation is sufficient if allowed by your IT policy) and run:

```powershell
.\scripts\setup.ps1
.\.venv\Scripts\python.exe -m relayctl scan
```

The installer uses a local virtual environment and a hash-pinned official PyPI wheel. It does not activate scripts, install kernel drivers, or modify system security. See [dependency acquisition and offline setup](docs/dependencies.md).

## Read-only communication

`scan` lists descriptors and performs no report I/O. It returns a device selector derived from the current USB path. Unknown devices remain visible but cannot be opened by the controller. Use `--all-hid` only when troubleshooting, and review its output for hardware identifiers before sharing.

Copy the **exact device selector** from your scan:

```powershell
.\.venv\Scripts\python.exe -m relayctl status --device DEVICE_SELECTOR
```

This retrieves the five-character board ID and firmware-reported relay mask; no control command is transmitted. USB serial descriptor and board ID are separate fields. Do not assume board IDs are unique.

## First unloaded bench test

After verifying the descriptors and reading a valid status, record the board ID. With all contact loads removed, operate one relay and check its indicator and continuity with a multimeter. Substitute your real selector and board ID:

```powershell
.\.venv\Scripts\python.exe -m relayctl set --device DEVICE_SELECTOR --board-id BOARD_ID --confirm-unloaded 1 on
.\.venv\Scripts\python.exe -m relayctl set --device DEVICE_SELECTOR --board-id BOARD_ID --confirm-unloaded 1 off
.\.venv\Scripts\python.exe -m relayctl all-off --device DEVICE_SELECTOR --board-id BOARD_ID --confirm-unloaded
```

The tool requires an explicit target, current board ID and unloaded-bench confirmation. It verifies the entire reported mask after each write, including channels that were not targeted. On a failed or short write, no automatic resend occurs because the relay may already have changed state. Re-read status and inspect the physical board. This is firmware readback, **not** independent physical contact confirmation.

Disconnect the external test supply when finished. Do not use this prototype for safety-critical switching. Do not run multiple control programs against the same board.

## Implementation

- `relayctl/protocol.py` — report framing, strict status parsing, channel validation.
- `relayctl/transport.py` — candidate enumeration, exact path selection, identity checks, HID writes, whole-mask readback.
- `relayctl/__main__.py` — CLI.
- `scripts/identify-usb.ps1` — Windows PnP identification and driver information without Python.
- `scripts/setup.ps1` — reproducible installation including offline wheel support.
- `tests/` — mock-device regression tests, no physical relays needed.
- `docs/protocol.md` — byte-level protocol and evidence.
- `docs/dependencies.md` — dependency and driver decision tree.

Run tests without HIDAPI:

```powershell
py -3.12 -m unittest discover -s tests -v
```

## Roadmap

### Phase 1: Identification and communication
- [x] Research Phipps historical documentation and alternative HID protocol.
- [x] Windows read-only PnP discovery.
- [x] Hash-pinned HIDAPI acquisition and import check.
- [x] Strict protocol framing, candidate discovery and readback-verified CLI.
- [x] Mock unit tests and CI workflow definition.
- [ ] Capture actual USB hardware IDs and descriptors.
- [ ] Confirm exact report layout and five-character board ID on hardware.
- [ ] Verify physical switching and coil power supply requirements on every channel.
- [ ] Confirm behavior at startup, unplug, power cycle, and controller crash.

### Phase 2: Production test fixture support
- [ ] GUI with detected device selection and individual relay controls.
- [ ] Timestamped logs and scripted relay sequences, with explicit enable and stop handling.
- [ ] Multi-board support and production-grade interlock design.
- [ ] Build a portable Windows distribution and validate on a clean workstation.

## License and acknowledgments

Original project code is MIT-licensed. Protocol facts were researched from the linked public documentation in the docs; no legacy executables, vendor DLLs, or third-party controller implementations are bundled. HIDAPI has its own license and should be obtained from its upstream package source.
