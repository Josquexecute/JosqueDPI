#Requires -Version 5.1
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$folder = Join-Path $PSScriptRoot 'windows'
$public = [Security.Cryptography.X509Certificates.X509Certificate2]::new((Join-Path $folder 'publisher.cer'))
$signer = Get-Item -LiteralPath ("Cert:\CurrentUser\My\" + $public.Thumbprint) -ErrorAction Stop
if (!$signer.HasPrivateKey -or $signer.NotBefore -gt [datetime]::Now -or $signer.NotAfter -le [datetime]::Now) { throw 'Dağıtım sertifikası kullanılamıyor.' }
$kit = Join-Path ([Environment]::GetFolderPath('ProgramFilesX86')) 'Windows Kits\10\bin'
$tool = Get-ChildItem -Path "$kit\*\x64\signtool.exe" -File |
    Where-Object { $_.Directory.Parent.Name -match '^\d+(\.\d+){3}$' } |
    Sort-Object { [version]$_.Directory.Parent.Name } -Descending | Select-Object -First 1
if (!$tool -or (Get-AuthenticodeSignature -FilePath $tool.FullName).Status -ne 'Valid') { throw 'Windows SDK SignTool bulunamadı veya imzası geçersiz.' }
& (Join-Path $PSScriptRoot 'Build.ps1')
$file = Join-Path $PSScriptRoot 'bin\JosqueDPI-Setup.exe'
& $tool.FullName sign /fd SHA256 /sha1 $public.Thumbprint /s My /d JosqueDPI $file
if ($LASTEXITCODE) { throw 'Authenticode imzalama başarısız.' }
& (Join-Path $PSScriptRoot 'tests\Signature.ps1') -File $file
$version = [version]([Diagnostics.FileVersionInfo]::GetVersionInfo($file).FileVersion)
$hash = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash
$bytes = [Text.Encoding]::ASCII.GetBytes("JosqueDPI|$($version.ToString(3))|$((Get-Item -LiteralPath $file).Length)|$hash")
Add-Type -AssemblyName System.Security
$info = [Security.Cryptography.Pkcs.ContentInfo]::new($bytes)
$signed = [Security.Cryptography.Pkcs.SignedCms]::new($info, $false)
$key = [Security.Cryptography.Pkcs.CmsSigner]::new($signer)
$key.IncludeOption = [Security.Cryptography.X509Certificates.X509IncludeOption]::EndCertOnly
$key.DigestAlgorithm = [Security.Cryptography.Oid]::new('2.16.840.1.101.3.4.2.1')
$signed.ComputeSignature($key)
$signed.CheckSignature($true)
[IO.File]::Copy($file, (Join-Path $folder 'JosqueDPI-Setup.exe'), $true)
[IO.File]::WriteAllBytes((Join-Path $folder 'current.p7m'), $signed.Encode())
"JosqueDPI $version  SHA256 $hash"
