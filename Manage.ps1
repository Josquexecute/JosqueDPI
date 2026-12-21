#Requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Install','Apply','Repair','Uninstall','Rollback')][string]$Action,
    [switch]$AcceptTerms, [switch]$UseHosts, [switch]$StartPaused,
    [ValidatePattern('^[A-Za-z0-9+/]+={0,2}$')][string]$Configuration,
    [ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$Expected,
    [switch]$ConfirmRemoval, [switch]$Interactive
)
$ErrorActionPreference = 'Stop'
# Developer CLI. The signed application owns all configuration and recovery logic.
$exe = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'JosqueDPI\JosqueDPI.exe'
if ($Action -eq 'Install') {
    if (!$AcceptTerms) { throw 'Kurulum için kullanım koşullarını okuyup onaylayın.' }
    $exe = Join-Path $PSScriptRoot 'bin\JosqueDPI-Setup.exe'
}
$options = @('--manage','tr','-Action',$Action)
if ($Action -eq 'Install') {
    $options += '-AcceptTerms'
    if ($StartPaused) { $options += '-StartPaused' }
}
if ($Action -eq 'Apply') {
    if (!$Expected -or !$Configuration) { throw 'Beklenen ayar özeti ve yeni ayarlar gerekli.' }
    $options += @('-Expected',$Expected,'-Configuration',$Configuration)
}
if ($UseHosts -and $Action -in @('Install','Apply')) { $options += '-UseHosts' }
$process = Start-Process -FilePath $exe -ArgumentList $options -WindowStyle Hidden -Wait -PassThru
if ($process.ExitCode) { throw "İşlem tamamlanamadı. Windows çıkış kodu $($process.ExitCode)." }
