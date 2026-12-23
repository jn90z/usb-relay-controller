<#
.SYNOPSIS
Unloaded bench test of each relay, one channel at a time.
.DESCRIPTION
Verifies firmware readback only. Observe the relay indicators/clicks and measure
contact continuity separately. Coil power is required for mechanical operation.
#>
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$Device,
    [Parameter(Mandatory)][ValidatePattern('\A[!-~]{5}\z')][string]$BoardId,
    [switch]$ConfirmUnloaded,
    [ValidateRange(250,30000)][int]$OnMilliseconds = 1000,
    [ValidateRange(0,30000)][int]$GapMilliseconds = 500
)
$ErrorActionPreference = 'Stop'
if (-not $ConfirmUnloaded) {
    throw 'Disconnect all contact loads and supply -ConfirmUnloaded before bench testing.'
}
$controller = Join-Path (Split-Path -Parent $PSScriptRoot) 'RelayController.ps1'
function Assert-Readback {
    param($Result, [string]$ExpectedMask)
    if ($Result.BoardId -cne $BoardId -or $Result.Device.Selector -ne $Device -or $Result.Mask -ne $ExpectedMask) {
        throw "Unexpected firmware readback (expected mask $ExpectedMask); inspect the board."
    }
}
$initial = & $controller -Action Status -Device $Device | ConvertFrom-Json
Assert-Readback $initial '0x00'
$count = [int]$initial.Device.ChannelCount
if ($count -notin @(1,2,4,8)) { throw 'Unexpected channel count.' }

Write-Host 'Firmware readback test only. Verify external coil power and physical contacts separately.'
$completed = $false
try {
    for ($channel = 1; $channel -le $count; $channel++) {
        $mask = '0x{0:X2}' -f (1 -shl ($channel - 1))
        Write-Host "Testing relay $channel ON"
        $on = & $controller -Action Set -Device $Device -BoardId $BoardId -Channel $channel -State On -ConfirmUnloaded | ConvertFrom-Json
        Assert-Readback $on $mask
        Start-Sleep -Milliseconds $OnMilliseconds
        $off = & $controller -Action Set -Device $Device -BoardId $BoardId -Channel $channel -State Off -ConfirmUnloaded | ConvertFrom-Json
        Assert-Readback $off '0x00'
        Write-Host "Relay $channel firmware readback PASSED" -ForegroundColor Green
        if ($GapMilliseconds -gt 0) { Start-Sleep -Milliseconds $GapMilliseconds }
    }
    $completed = $true
}
finally {
    # One best-effort all-off cleanup, not a repeat of a failed command.
    # The device can retain state on disconnect; an error requires physical intervention.
    try {
        $result = & $controller -Action AllOff -Device $Device -BoardId $BoardId -ConfirmUnloaded | ConvertFrom-Json
        Assert-Readback $result '0x00'
        Write-Host 'Final firmware mask: 0x00 (all OFF)' -ForegroundColor Green
    }
    catch {
        Write-Warning 'All-off cleanup not verified. Disconnect the coil supply safely and inspect the board.'
        if ($completed) { throw }
    }
}
