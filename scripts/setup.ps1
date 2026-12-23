# Compatibility entry point: no setup or package installation is necessary.
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
& (Join-Path $root 'RelayController.ps1') -Action Scan
