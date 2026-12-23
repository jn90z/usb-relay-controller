# Run in a fresh Windows PowerShell process; compiles tests and production source together.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Add-Type -Path @((Join-Path $root 'src\RelayHid.cs'), (Join-Path $PSScriptRoot 'RelayTests.cs'))
$count = [UsbRelay.Tests.RelayTests]::Run()
Write-Host "$count simulated regression tests passed."
# Verify the CLI refuses an unconfirmed write before invoking any HID API.
try {
    & (Join-Path $root 'RelayController.ps1') -Action Set -Device 'invalid' -BoardId 'AB123' -Channel 1 -State On
    throw 'FAIL: missing confirmation accepted.'
} catch {
    if ($_.Exception.Message -notlike '*ConfirmUnloaded*') { throw }
}
Write-Host 'CLI write authorization check passed.'
