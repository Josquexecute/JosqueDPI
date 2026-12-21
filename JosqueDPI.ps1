#Requires -Version 5.1
[CmdletBinding()]
param([switch]$Setup)
$ErrorActionPreference = 'Stop'
if ($Setup) {
    & (Join-Path $PSScriptRoot 'Build.ps1')
    $exe = Join-Path $PSScriptRoot 'bin\JosqueDPI-Setup.exe'
} else {
    $exe = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'JosqueDPI\JosqueDPI.exe'
}
Start-Process -FilePath $exe -WindowStyle Normal
