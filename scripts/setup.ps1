# Windows x64 + Python 3.12; installs only a hash-pinned user-mode HIDAPI wheel.
# No activation, administrator elevation, OS driver replacement, or legacy DLL.
[CmdletBinding()]
param([string]$WheelDirectory)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (-not (Get-Command py -ErrorAction SilentlyContinue)) {
        throw 'Install 64-bit Python 3.12 for your user account from https://www.python.org/downloads/windows/ or ask IT.'
    }
    & py -3.12 -c "import sys, struct; assert sys.platform == 'win32' and struct.calcsize('P') == 8"
    if ($LASTEXITCODE -ne 0) { throw '64-bit Python 3.12 is required.' }
    & py -3.12 -m venv .venv
    if ($LASTEXITCODE -ne 0) { throw 'Virtual environment creation failed.' }
    $python = Join-Path $root '.venv\Scripts\python.exe'
    $options = @('--isolated','--disable-pip-version-check','install','--require-hashes','--only-binary=:all:','--no-deps','-r','requirements-win-x64.txt')
    if ($WheelDirectory) {
        $options += @('--no-index','--find-links',(Resolve-Path $WheelDirectory).Path)
    } else {
        $options += @('--index-url','https://pypi.org/simple')
    }
    & $python -m pip @options
    if ($LASTEXITCODE -ne 0) { throw 'HIDAPI installation failed. No Windows drivers were modified.' }
    & $python -c "import hid; assert callable(hid.enumerate) and callable(hid.device); print('HIDAPI import OK')"
    if ($LASTEXITCODE -ne 0) { throw 'HIDAPI import failed.' }
    & $python -m unittest discover -s tests -v
    if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
    Write-Host 'Ready. Run .\.venv\Scripts\python.exe -m relayctl scan'
} finally {
    Pop-Location
}
