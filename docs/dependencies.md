# Dependencies and driver decision tree

## 1. Identify first

Run scripts/identify-usb.ps1 before installing anything. If the board appears as HIDClass with a functional device status and a Microsoft HID service, do not replace the OS driver.

Official documentation: https://learn.microsoft.com/en-us/windows-hardware/drivers/hid/hid-transports

If the added device is a COM port instead, record its VID/PID and hardware IDs. A virtual COM port implies a different transport; the HID controller is not compatible with it. Common bridges include WCH CH340/CH341, Silicon Labs CP210x and FTDI. Do not assume any specific chip or baud rate from the listing. Use the driver Windows Update provides or obtain the signed driver for the identified chipset from its official vendor:
- WCH: https://www.wch-ic.com/downloads/CH341SER_EXE.html
- Silicon Labs: https://www.silabs.com/developers/usb-to-uart-bridge-vcp-drivers
- FTDI: https://ftdichip.com/drivers/vcp-drivers/

These are conditional links, not required installs. If an unknown USB device appears instead, inspect Device Manager's problem code and test the USB cable, external power and port. Consult IT before installing drivers on a managed system.

## 2. Native Windows HID access (no install)

The controller runs in Windows PowerShell 5.1 and compiles its included C# source using the built-in Add-Type cmdlet. It uses the Windows DLLs already supplied by the operating system:

- setupapi.dll: enumerate present HID device interfaces and resolve interface paths.
- kernel32.dll: open the selected HID interface via CreateFileW.
- hid.dll: query HID descriptors/capabilities and read/write feature reports.

Microsoft reference documentation:

- https://learn.microsoft.com/en-us/windows-hardware/drivers/hid/finding-and-opening-a-hid-collection
- https://learn.microsoft.com/en-us/windows/win32/api/setupapi/nf-setupapi-setupdigetdeviceinterfacedetailw
- https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/hidpi/ns-hidpi-_hidp_caps
- https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/hidsdi/nf-hidsdi-hidd_getfeature
- https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/hidsdi/nf-hidsdi-hidd_setfeature

No Python, pip, HIDAPI package, PowerShell Gallery module, Phipps library, or separate driver installer is needed when the board matches a functioning native USB HID device. A managed workstation may prevent Add-Type or script execution; consult IT in that case rather than changing policy. Run `RelayController.ps1 -Action Scan` directly; no network connection is needed after obtaining the repository.

## 3. Legacy Phipps software

- Guide: https://www.phippselectronics.com/support/usb-relay-control-board/
- Historical download page: https://www.phippselectronics.com/support/usb-relay-software/
- Historical ZIP target: https://static.phippselectronics.com.au/software/usb_relay/USBRelayExtLib.zip

Phipps explicitly describes the download as historical. The ZIP's availability, contents, signature and redistribution permission have not been verified. It is not needed by the candidate HID backend. Do not run an unknown legacy installer or redistribute the archive. If protocol investigation requires it, obtain it from the original vendor and verify provenance first.
