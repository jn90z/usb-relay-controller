<#
.SYNOPSIS
Read-only USB HID relay discovery and explicit unloaded bench control.
.DESCRIPTION
Run from Windows PowerShell 5.1. Uses Windows HID APIs loaded via Add-Type.
No downloads, installs, driver changes or relay writes on Scan or Status.
#>
[CmdletBinding()]
param(
    [ValidateSet('Scan','Status','Set','AllOff')][string]$Action = 'Scan',
    [string]$Device,
    [string]$BoardId,
    [ValidateRange(1,8)][int]$Channel,
    [ValidateSet('On','Off')][string]$State,
    [switch]$ConfirmUnloaded
)
$ErrorActionPreference = 'Stop'

# Validate the intended action before opening a device.
if ($Action -ne 'Scan' -and [string]::IsNullOrWhiteSpace($Device)) {
    throw 'Supply -Device with the exact Selector from Scan.'
}
if ($Action -in @('Set','AllOff')) {
    if (-not $ConfirmUnloaded -or $BoardId -cnotmatch '^[!-~]{5}$') {
        throw 'Supply -BoardId from Status and -ConfirmUnloaded after disconnecting all contact loads.'
    }
}
if ($Action -eq 'Set' -and (-not $PSBoundParameters.ContainsKey('Channel') -or -not $State)) {
    throw 'Set requires -Channel 1 through 8 and -State On or Off.'
}

if (-not ('UsbRelay.Controller' -as [type])) {
    Add-Type -Path (Join-Path $PSScriptRoot 'src\RelayHid.cs') -ErrorAction Stop
}

if ($Action -eq 'Scan') {
    $devices = @([UsbRelay.Controller]::Scan())
    ConvertTo-Json -InputObject $devices -Depth 4
    if ($devices.Count -eq 0) {
        Write-Warning 'No matching HID candidate. Run scripts\identify-usb.ps1 for driver and USB identification.'
    }
    return
}
$result = switch ($Action) {
    'Status' { [UsbRelay.Controller]::Status($Device) }
    'Set' { [UsbRelay.Controller]::Set($Device, $BoardId, $Channel, ($State -eq 'On'), $ConfirmUnloaded.IsPresent) }
    'AllOff' { [UsbRelay.Controller]::AllOff($Device, $BoardId, $ConfirmUnloaded.IsPresent) }
}
$states = @(for ($i = 1; $i -le $result.Device.ChannelCount; $i++) {
    [pscustomobject]@{ Channel = $i; State = $(if ($result.State.IsOn($i)) {'ON'} else {'OFF'}) }
})
[pscustomobject]@{
    Device = $result.Device
    BoardId = $result.State.BoardId
    Mask = ('0x{0:X2}' -f $result.State.Mask)
    RawStatusReport = $result.State.RawReportHex
    Channels = $states
    Verification = 'Firmware-reported state, not independent physical contact feedback'
} | ConvertTo-Json -Depth 5
