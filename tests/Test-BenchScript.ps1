# Exercise the script using a temporary fake controller; no device I/O.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$temp = Join-Path ([System.IO.Path]::GetTempPath()) ('relay-mock-' + [guid]::NewGuid().ToString('N'))
try {
    New-Item -ItemType Directory -Path (Join-Path $temp 'scripts') -Force | Out-Null
    Copy-Item (Join-Path $root 'scripts\test-relay-channels.ps1') (Join-Path $temp 'scripts')
    @'
[CmdletBinding()]
param($Action,$Device,$BoardId,$Channel,$State,[switch]$ConfirmUnloaded)
$m = $global:RelayBenchMock
$m.Calls.Add("$Action/$Channel/$State")
if ($Action -in @('Set','AllOff') -and -not $ConfirmUnloaded) { throw 'Unconfirmed write' }
switch ($Action) {
    'Set' {
        if ($m.FailSet) { throw 'Simulated write failure' }
        if ($State -eq 'On') { $m.Mask = $m.Mask -bor (1 -shl ($Channel - 1)) }
        else { $m.Mask = $m.Mask -band (-bnot (1 -shl ($Channel - 1))) }
    }
    'AllOff' { $m.Mask = 0 }
}
[pscustomobject]@{
    Device = [pscustomobject]@{Selector=$Device;ChannelCount=8}
    BoardId = 'ABCDE'
    Mask = ('0x{0:X2}' -f $m.Mask)
} | ConvertTo-Json -Depth 3
'@ | Set-Content -Path (Join-Path $temp 'RelayController.ps1') -Encoding ASCII

    $test = Join-Path $temp 'scripts\test-relay-channels.ps1'
    function New-Mock {
        param([int]$Mask = 0,[switch]$FailSet)
        $global:RelayBenchMock = @{
            Mask = $Mask; FailSet = $FailSet.IsPresent
            Calls = [System.Collections.Generic.List[string]]::new()
        }
    }
    function Assert-True($Condition,[string]$Message) { if (-not $Condition) { throw $Message } }
    function Assert-Rejected([scriptblock]$Run) {
        $failed = $false
        try { & $Run } catch { $failed = $true }
        if (-not $failed) { throw 'Expected bench test to reject operation.' }
    }
    $argsForTest = @{Device='example';BoardId='ABCDE';OnMilliseconds=250;GapMilliseconds=0}
    New-Mock
    & $test @argsForTest -ConfirmUnloaded
    $c = $global:RelayBenchMock.Calls
    Assert-True ($c.Count -eq 18 -and $global:RelayBenchMock.Mask -eq 0) 'Incorrect command count or final mask'
    for ($i=1; $i -le 8; $i++) {
        Assert-True ($c[2*$i-1] -eq "Set/$i/On" -and $c[2*$i] -eq "Set/$i/Off") "Unexpected sequence at channel $i"
    }
    Assert-True ($c[17] -eq 'AllOff//') 'Missing final all-off'
    New-Mock -Mask 1
    Assert-Rejected { & $test @argsForTest -ConfirmUnloaded }
    Assert-True ($global:RelayBenchMock.Calls.Count -eq 1) 'Nonzero start state should block writes'
    New-Mock -FailSet
    Assert-Rejected { & $test @argsForTest -ConfirmUnloaded }
    Assert-True ($global:RelayBenchMock.Calls.Count -eq 3 -and $global:RelayBenchMock.Calls[2] -eq 'AllOff//') 'Failed command should stop sequence and attempt all-off'
    New-Mock
    Assert-Rejected { & $test @argsForTest }
    Assert-True ($global:RelayBenchMock.Calls.Count -eq 0) 'Unconfirmed test should not contact device'
    Write-Host 'Four bench-script mock tests passed.'
}
finally {
    Remove-Variable -Name RelayBenchMock -Scope Global -ErrorAction SilentlyContinue
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Recurse -Force }
}
