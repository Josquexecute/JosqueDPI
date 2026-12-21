#Requires -Version 5.1
[CmdletBinding()]param([Parameter(Mandatory)][string]$File)
$ErrorActionPreference = 'Stop'
$public = [Security.Cryptography.X509Certificates.X509Certificate2]::new((Join-Path (Split-Path $PSScriptRoot -Parent) 'windows\publisher.cer'))
$auth = Get-AuthenticodeSignature -LiteralPath $File
if ($public.HasPrivateKey -or !$auth.SignerCertificate -or
    [Convert]::ToBase64String($auth.SignerCertificate.RawData) -cne [Convert]::ToBase64String($public.RawData)) {
    throw [Security.Cryptography.CryptographicException]::new('Kurucu imzası yayıncıyla eşleşmiyor.')
}
if ($auth.Status -ne 'Valid') {
    # Windows PowerShell groups CERT_E_UNTRUSTEDROOT with unrelated UnknownError values.
    # Fail closed when this host cannot report the exact WinVerifyTrust result.
    $field = $auth.GetType().GetField('win32Error','Instance,NonPublic')
    if ($public.Subject -ne $public.Issuer -or !$field -or $field.GetValue($auth).ToString('X8') -ne '800B0109' -or
        (Get-Date) -lt $public.NotBefore -or (Get-Date) -ge $public.NotAfter) {
        throw [Security.Cryptography.CryptographicException]::new("Windows imza kontrolü başarısız. $($auth.Status)")
    }
    'PASS  Authenticode yayıncısı eşleşti. Windows bu köke güvenmiyor (CERT_E_UNTRUSTEDROOT).'
} else { 'PASS  Windows Authenticode imzası ve yayıncı doğrulandı.' }
