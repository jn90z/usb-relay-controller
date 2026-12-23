# Target board communication validation

Recorded 2026-12-23 from a user-operated Windows PowerShell 5.1 session. This record summarizes evidence without publishing the unique board identifier, interface selector, local paths, or raw personal console log.

## Observed descriptors

| Field | Value |
|---|---|
| Hardware target | Shanbor 12 V 8-channel USB relay (ASIN B08KF31MCD) |
| USB VID:PID | 16C0:05DF |
| Manufacturer | www.dcttech.com |
| Product | USBRelay8 |
| USB serial descriptor | Empty |
| Firmware board identifier | Five printable ASCII characters; value omitted |
| Feature report length | 9 bytes |
| Number of channels | 8 |
| Host interface | Native Windows HID; no Python or third-party driver required |

## Results

| Test | Evidence | Outcome |
|---|---|---|
| Enumeration | Matching descriptors and capability length | Passed |
| Status | Initial mask 0x00 and valid five-character board ID | Passed |
| Channel 1 ON | Mask 0x01 | Passed |
| Channel 1 ON repeated | Mask remained 0x01 | Passed |
| Channel 1 OFF | Mask 0x00 | Passed |
| Each channel 1–8 ON/OFF | All eight commands reported successful full-mask verification during the one-channel-at-a-time sequence | Passed (firmware only) |
| All OFF | Final mask 0x00 | Passed (firmware only) |
| Mechanical actuation | Operator confirms audible ON/OFF clicks and illuminated indicators | Observed |

The original channel-1 commands were run without an external coil power supply connected. After the later eight-channel sequence, the operator confirmed audible relay clicks on ON/OFF and illuminated board indicators. This establishes observed mechanical actuation in addition to firmware readback, but does not establish measured contact continuity or load-switching performance.

## Physical verification remains pending

- Use the correctly rated and polarity-checked external 12 VDC input, with all relay contact loads disconnected.
- Measure isolated COM-to-NO/NC continuity for each channel in both commanded states. Audible/visible actuation was reported during the sequence.
- Verify behavior on USB disconnect, coil-supply removal/restoration, power cycle, and application exit.
- The state mask is a report of firmware logic, not a measurement of coil current or contact position. Software cannot infer that the coil supply is present from these reports.

Do not connect a production load or treat an all-OFF status as a safety interlock during validation.
