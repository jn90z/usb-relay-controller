# Protocol: DCTTech-compatible USB HID

## Evidence and uncertainty

- Target product: https://www.amazon.com/dp/B08KF31MCD (Shanbor 12 V, eight channels). Retail review mirror: https://www.desertcart.in/products/537555598-smart-board-usb-relay-12v-8-channel-relay-controller-switch
- Phipps guide: https://www.phippselectronics.com/support/usb-relay-control-board/
- Historical software listing: https://www.phippselectronics.com/support/usb-relay-software/
- HID descriptors and five-character board ID: https://github.com/pavel-a/usb-relay-hid/blob/master/doc/hidrelay.md
- Public protocol references: https://github.com/pavel-a/usb-relay-hid/blob/master/lib/usb_relay_lib.c and https://github.com/ondrej1024/crelay/blob/master/relays/HID-API-compatible/README
- Microsoft HID report API: https://learn.microsoft.com/en-us/windows-hardware/drivers/ddi/hidsdi/nf-hidsdi-hidd_getfeature

The target board has now been observed with the expected VID/PID, manufacturer, product, nine-byte feature report and successful ON/OFF firmware readback. See hardware-validation.md. The USB microcontroller itself is not identified. Listing data describes a ULN2803, which is a coil driver, not the USB controller. No particular USB MCU has been verified.

## Descriptor matching

The candidate expects 16C0:05DF, a DCTTech manufacturer string, and USBRelay1/2/4/8 product string. The shared VID/PID is insufficient by itself. Unknown variants are listed but not opened. Add alternate identities only after obtaining descriptor evidence and testing their protocol safely.

## Expected report framing

Use HID feature reports, not arbitrary serial bytes. The native Windows HID feature report buffer is nine bytes including the leading zero report ID. Offsets below are zero-based.

| Offset | Status read result | Channel write |
|---:|---|---|
| 0 | Report ID = 00 | 00 |
| 1 | Board ID character 1 | FF (energize) or FD (de-energize) |
| 2 | Board ID character 2 | Channel number, 1-based |
| 3–5 | Board ID characters 3–5 | 00 |
| 6–7 | Reserved / not interpreted | 00 |
| 8 | Mask of energized relays | 00 |

Read: HidD_GetFeature with a nine-byte zero-initialized buffer. The controller requires FeatureReportByteLength = 9 from HidP_GetCaps; if the API fails or returned report ID, printable ID or channel mask is unexpected, stop. Some implementations return a different report layout; this initial project intentionally avoids guessing.

Writes use HidD_SetFeature with nine bytes. Examples (hex):

- Channel 1 ON: 00 FF 01 00 00 00 00 00 00
- Channel 1 OFF: 00 FD 01 00 00 00 00 00 00
- All OFF: 00 FC 00 00 00 00 00 00 00

Status bit zero corresponds to channel 1, bit seven to channel 8. The firmware mask is not proof of mechanical contact state. The all-on and serial-number-change commands are not exposed in this prototype.

## Remaining hardware validation

Record board photos (front/back), markings, external power requirements, PnP driver service/provider and measured contact continuity for each isolated relay. Audible mechanical actuation and LED behavior have been observed. The target HID descriptors and firmware readback are already recorded in hardware-validation.md. Test state persistence independently. Do not infer the hardware results from mock tests.

## Native Windows implementation

The controller checks report length using HidP_GetCaps before opening the command path. Selected interface descriptors are re-read on the actual report handle. Native API success is a Boolean, not a byte count; successful status reads still require valid contents.
