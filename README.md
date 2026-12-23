# USB Relay Controller

Windows PowerShell 5.1 controller for generic USB relay modules. Initial target: the 12 V, 8-channel Shanbor board (ASIN B08KF31MCD). The DCTTech HID protocol is a **candidate**, not a confirmed identification of that hardware.

## Requirements

- Windows 10/11 with built-in Windows PowerShell 5.1 and the standard Windows HID driver.
- No Python, pip, additional PowerShell modules, vendor DLLs, or administrator privileges normally required.
- PowerShell's built-in Add-Type compiles the included C# source in memory to invoke Windows native HID and SetupAPI functions. No separate C# compiler installation or build is needed. Managed PC application control may prohibit Add-Type; consult IT rather than bypass security policy.

## 1. Identify the relay

Disconnect all loads from relay terminals before connecting the board. Use the external DC supply specified on the physical board. Do not connect mains or a production fixture during development. Firmware may retain relay state after USB disconnect, power interruptions or process exit. Software OFF is not a safety interlock.

From the project root in Windows PowerShell:

```powershell
.\scripts\identify-usb.ps1
```

Follow the prompts to compare USB devices before/after connecting the relay. Capture the resulting JSON: PnP instance ID, hardware IDs, class, driver service, provider, version and problem code. If organizational policy prevents script execution, use Device Manager > Properties > Details > Hardware Ids or consult IT.

Expected **candidate** identifiers: VID `16C0`, PID `05DF`, manufacturer `www.dcttech.com`, product `USBRelay8`. The VID/PID is shared by other devices; the controller also validates manufacturer, product and reported feature report length.

## 2. Scan without installing anything

```powershell
.\RelayController.ps1 -Action Scan
```

This uses native Windows SetupAPI to enumerate interfaces and opens matching VID/PID handles with zero requested access to query descriptors and capabilities; it performs **no feature report I/O and no relay writes**. It shows candidate devices, including unsupported descriptors or failed metadata probes. If the result is empty, run Step 1; the board may use another VID/PID or transport.

There is no dependency installer. The older `scripts/setup.ps1` name remains as a compatibility shortcut for Scan.

## 3. Read board status

Copy the exact `Selector` from the scan. It is a hash of a USB interface path and may change after moving or reconnecting the device.

```powershell
.\RelayController.ps1 -Action Status -Device DEVICE_SELECTOR
```

The selected interface must match the supported descriptors and report length. Status opens it read-only and uses the native HID get-feature API to retrieve the five-character board ID, raw report, firmware-reported mask and individual states. USB serial descriptor and board ID are distinct; do not assume either is unique.

## 4. First unloaded bench test

After verifying the descriptors and reading valid status, record the board ID. With every contact load removed, operate one relay and check its LED and continuity with a multimeter. Substitute the actual selector and ID:

```powershell
.\RelayController.ps1 -Action Set -Device DEVICE_SELECTOR -BoardId BOARD_ID -Channel 1 -State On -ConfirmUnloaded
.\RelayController.ps1 -Action Set -Device DEVICE_SELECTOR -BoardId BOARD_ID -Channel 1 -State Off -ConfirmUnloaded
.\RelayController.ps1 -Action AllOff -Device DEVICE_SELECTOR -BoardId BOARD_ID -ConfirmUnloaded
```

Writes require an explicit matching device and board ID, unloaded-bench confirmation, validated channel bounds, and firmware status before the command. The controller verifies the entire post-write mask (including other channels). It never resends a potentially executed failed write. Re-read status and inspect the physical board if the result is uncertain. Reported status is not independent proof that a mechanical contact moved. Disconnect the external test supply when finished. Do not operate with multiple controllers simultaneously.

## Implementation

- `RelayController.ps1` — main PowerShell 5.1 entry point (Scan, Status, Set, AllOff).
- `src/RelayHid.cs` — original C# interop, strict device matching, native HID reports, protocol framing and state checks.
- `scripts/identify-usb.ps1` — native PnP driver identification.
- `scripts/setup.ps1` — compatibility shortcut; no software installs.
- `tests/` — dependency-free mock regression tests.
- `docs/protocol.md` — byte-level protocol and evidence.
- `docs/dependencies.md` — native APIs and driver decision tree.

Run regression tests in a fresh Windows PowerShell 5.1 session:

```powershell
.\tests\Test-Relay.ps1
```

CI compiles with Windows PowerShell 5.1, runs mock tests, invokes read-only native enumeration, and validates scripts parse. It cannot validate a physical USB relay. The former Python implementation is preserved in repository history (commit e1b3620ad305050e24a5902baf72010b30613126) and is no longer required or maintained on main.

## Roadmap

### Phase 1: Identification and communication
- [x] Research legacy Phipps software and candidate HID protocol.
- [x] Windows read-only PnP and native HID discovery without Python.
- [x] Native Windows feature-report communication, strict descriptor checks and verified CLI.
- [x] Mock regression tests, Windows PowerShell CI workflow.
- [ ] Capture actual USB hardware IDs and descriptors.
- [ ] Confirm exact report layout and five-character board ID on hardware.
- [ ] Verify physical switching and supply requirements on every channel.
- [ ] Confirm behavior at startup, unplug, power cycle, and controller crash.

### Phase 2: Production test fixture support
- [ ] Windows Forms GUI with detected device selection and individual relay controls.
- [ ] Timestamped logs and scripted sequences, with explicit enable and stop handling.
- [ ] Multi-board support and production-grade interlock design.
- [ ] Validate on a clean Windows workstation.

## License and acknowledgments

Original source is MIT-licensed. Protocol facts are documented in docs/protocol.md; no legacy executables, external libraries, or vendor DLLs are bundled.
