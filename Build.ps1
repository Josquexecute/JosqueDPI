#Requires -Version 5.1
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$compiler = Join-Path ([System.Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Windows PowerShell 5.1 ve .NET Framework 4.8 gerekiyor.' }
$outDir = Join-Path $PSScriptRoot 'bin'
[void][IO.Directory]::CreateDirectory($outDir)
$exe = Join-Path $outDir 'JosqueDPI.exe'
$icon = Join-Path $PSScriptRoot 'JosqueDPI.ico'
$src = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'Engine') -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName)
& $compiler /nologo /target:winexe /platform:anycpu /optimize+ /warnaserror+ /utf8output /reference:System.ServiceProcess.dll /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll "/win32icon:$icon" "/out:$exe" @src
if ($LASTEXITCODE -ne 0) { throw 'JosqueDPI derlenemedi.' }
Write-Host "Derlendi  $exe"
