# Dependencies and driver decision tree

## 1. Identify first

Run scripts/identify-usb.ps1 before installing anything. If the board appears as HIDClass with a functional device status and a Microsoft HID service, do not replace the OS driver.

Official documentation: https://learn.microsoft.com/en-us/windows-hardware/drivers/hid/hid-transports

If the added device is a COM port instead, record its VID/PID and hardware IDs. A virtual COM port implies a different transport; the HID controller is not compatible with it. Common bridges include WCH CH340/CH341, Silicon Labs CP210x and FTDI. Do not assume any specific chip or baud rate from the listing. Use the driver Windows Update provides or obtain the signed driver for the identified chipset from its official vendor:
- WCH: https://www.wch-ic.com/downloads/CH341SER_EXE.html
- Silicon Labs: https://www.silabs.com/developers/usb-to-uart-bridge-vcp-drivers
- FTDI: https://ftdichip.com/drivers/vcp-drivers/

These are conditional links, not required installs. If an unknown USB device appears instead, inspect Device Manager's problem code and test the USB cable, external power and port. Consult IT before installing drivers on a managed system.

## 2. User-mode HID library (HID device only)

Python: https://www.python.org/downloads/windows/ (64-bit CPython 3.12).
HIDAPI Python distribution: https://pypi.org/project/hidapi/
Upstream: https://github.com/trezor/cython-hidapi and https://github.com/libusb/hidapi

The PyPI distribution is named hidapi; its Python import is hid. Do not install an unrelated package named hid. The project pins the official Windows CPython 3.12 x86-64 binary and its published SHA-256 in requirements-win-x64.txt. No vendor DLL, libusb-win32, WinUSB, Zadig, or Phipps driver should be installed to replace a functioning native HID driver.

Run scripts/setup.ps1 for isolated installation. For offline use, download the exact hash-pinned wheel on an approved 64-bit Windows machine with Python 3.12:

```powershell
py -3.12 -m pip --isolated download --index-url https://pypi.org/simple --require-hashes --only-binary=:all: --no-deps -r requirements-win-x64.txt -d wheelhouse
```

Transfer the wheelhouse directory through an approved channel and run:

```powershell
.\scripts\setup.ps1 -WheelDirectory .\wheelhouse
```

The installer checks the hash again and uses no package index for offline installation. If corporate policy blocks Python or scripts, use the PnP instructions in Device Manager first rather than circumventing that policy.

## 3. Legacy Phipps software

- Guide: https://www.phippselectronics.com/support/usb-relay-control-board/
- Historical download page: https://www.phippselectronics.com/support/usb-relay-software/
- Historical ZIP target: https://static.phippselectronics.com.au/software/usb_relay/USBRelayExtLib.zip

Phipps explicitly describes the download as historical. The ZIP's availability, contents, signature and redistribution permission have not been verified. It is not needed by the candidate HID backend. Do not run an unknown legacy installer or redistribute the archive. If protocol investigation requires it, obtain it from the original vendor and verify provenance first.
