# Read-only Windows PowerShell 5.1 diagnostic. No installations or relay writes.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
function Get-UsbSnapshot {
    $devices = Get-PnpDevice -PresentOnly
    @($devices | Where-Object {
        $_.InstanceId -match '^(USB|HID)\\VID_' -or $_.Class -eq 'Ports'
    } | Select-Object Status, Class, FriendlyName, InstanceId)
}
Write-Host 'Disconnect the relay USB cable. Leave other USB devices unchanged.'
[void](Read-Host 'Press Enter when ready')
$before = Get-UsbSnapshot
Write-Host 'Connect the relay USB cable and its correctly rated external DC power if required.'
[void](Read-Host 'Press Enter when Device Manager has settled')
$after = Get-UsbSnapshot
$added = @($after | Where-Object { $_.InstanceId -notin $before.InstanceId })
if ($added.Count -eq 0) {
    Write-Warning 'No new USB/HID/COM devices detected. Check cable, supply, USB port, and Device Manager.'
    return
}
$result = foreach ($d in $added) {
    $props = @{}
    foreach ($key in @('DEVPKEY_Device_HardwareIds','DEVPKEY_Device_CompatibleIds','DEVPKEY_Device_Service',
                       'DEVPKEY_Device_DriverProvider','DEVPKEY_Device_DriverVersion','DEVPKEY_Device_ProblemCode')) {
        $p = Get-PnpDeviceProperty -InstanceId $d.InstanceId -KeyName $key -ErrorAction SilentlyContinue
        $props[$key] = $p.Data
    }
    [pscustomobject]@{
        Status = $d.Status
        Class = $d.Class
        FriendlyName = $d.FriendlyName
        InstanceId = $d.InstanceId
        HardwareIds = $props['DEVPKEY_Device_HardwareIds']
        CompatibleIds = $props['DEVPKEY_Device_CompatibleIds']
        Service = $props['DEVPKEY_Device_Service']
        DriverProvider = $props['DEVPKEY_Device_DriverProvider']
        DriverVersion = $props['DEVPKEY_Device_DriverVersion']
        ProblemCode = $props['DEVPKEY_Device_ProblemCode']
    }
}
$result | ConvertTo-Json -Depth 5
Write-Host 'Review output before sharing: device instance paths may contain unique hardware identifiers.'
