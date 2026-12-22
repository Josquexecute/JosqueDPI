#Requires -Version 5.1
[CmdletBinding()]param([switch]$Live)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$setup = Join-Path $root 'windows\JosqueDPI-Setup.exe'
$manifest = [IO.File]::ReadAllBytes((Join-Path $root 'windows\current.p7m'))
$bytes = [IO.File]::ReadAllBytes($setup)
$assembly = [Reflection.Assembly]::Load($bytes)
$type = $assembly.GetType('UpdatePackage',$true)
$flags = [Reflection.BindingFlags]'NonPublic,Instance'
$constructor = $type.GetConstructors($flags)[0]
$verify = $type.GetMethod('Verify',$flags)
function Read-Package([byte[]]$Data) { $constructor.Invoke((,$Data)) }
function Check-Rejected([scriptblock]$Attempt) {
    try { & $Attempt | Out-Null } catch {
        if ($_.Exception.GetBaseException() -is [Security.Cryptography.CryptographicException] -or
            $_.Exception.GetBaseException() -is [IO.InvalidDataException]) { return }
        throw
    }
    throw 'Paket hatalı olduğu halde kabul edildi.'
}
$package = Read-Package $manifest
$verify.Invoke($package,(,$bytes))
$version = $type.GetField('Version',$flags).GetValue($package)
if ($version.ToString() -ne $assembly.GetType('JosqueProxy').GetField('Version').GetRawConstantValue() -or
    $type.GetMethod('NewerThan',$flags).Invoke($package,@($version.ToString())) -or
    $type.GetMethod('NewerThan',$flags).Invoke($package,@('99.0.0')) -or
    !$type.GetMethod('NewerThan',$flags).Invoke($package,@('2.0.1')) -or
    !$type.GetMethod('NewerThan',$flags).Invoke($package,@('1.1.0'))) {throw 'Güncelleme sürüm sıralaması hatalı.'}
& (Join-Path $PSScriptRoot 'Signature.ps1') -File $setup
"PASS  JosqueDPI $version, CMS imzası, yayıncı, dosya özeti ve sürüm sıralaması."
$dir = Join-Path $root ('.local\cache-' + [guid]::NewGuid().ToString('N'))
$cache = $type.GetMethod('CacheInstaller',$flags)
$script:downloads = 0
$fetch = [Func[byte[]]]{ $script:downloads++; return ,$bytes }
try {
    $cache.Invoke($package,@([string]$dir,$fetch))
    $saved = $type.GetField('installer',$flags).GetValue($package)
    $cache.Invoke((Read-Package $manifest),@([string]$dir,$fetch))
    if ($script:downloads -ne 1 -or 'ZoneId=3' -notin (Get-Content -LiteralPath $saved -Stream Zone.Identifier)) { throw 'Önbellek veya internet işareti hatalı.' }
    $changed=$bytes.Clone()
    $changed[500]=$changed[500] -bxor 1
    [IO.File]::WriteAllBytes($saved,$changed)
    $cache.Invoke($package,@([string]$dir,$fetch))
    if ($script:downloads -ne 2) { throw 'Değiştirilmiş kurucu tekrar indirilmedi.' }
    $verify.Invoke($package,(,[IO.File]::ReadAllBytes($saved)))
    'PASS  Doğrulanmış indirme yeniden kullanıldı, değiştirilmiş kopya yenilendi.'
} finally {
    if ($saved -and (Split-Path -Parent $saved) -eq $dir -and (Test-Path -LiteralPath $saved)) { Remove-Item -LiteralPath $saved }
    if (Test-Path -LiteralPath $dir) { [IO.Directory]::Delete($dir) }
}
$damaged = $bytes.Clone()
$damaged[1024] = $damaged[1024] -bxor 1
Check-Rejected { $verify.Invoke($package,(,$damaged)) }
$invalid = Join-Path $root ('.local\modified-' + [guid]::NewGuid().ToString('N') + '.exe')
[void][IO.Directory]::CreateDirectory((Split-Path $invalid -Parent))
$save = $type.GetMethod('SaveInstaller',$flags)
try {
    Check-Rejected { $save.Invoke($package,@([string]$invalid,$damaged)) }
    if ([IO.File]::Exists($invalid)) { throw 'Geçersiz paket kaydedildi.' }
    $save.Invoke($package,@([string]$invalid,$bytes))
    $verify.Invoke($package,(,[IO.File]::ReadAllBytes($invalid)))
    $zone = Get-Content -LiteralPath $invalid -Stream Zone.Identifier
    if ('ZoneId=3' -notin $zone) { throw 'Windows internet işareti eksik.' }
    'PASS  Güncelleyici imzalı kurucuyu kaydetti, ZoneId=3 ve SHA-256 doğrulandı.'
} finally { if (Test-Path -LiteralPath $invalid) { Remove-Item -LiteralPath $invalid } }
try {
    [IO.File]::WriteAllBytes($invalid,$damaged)
    Check-Rejected { & (Join-Path $PSScriptRoot 'Signature.ps1') -File $invalid }
} finally { if (Test-Path -LiteralPath $invalid) { Remove-Item -LiteralPath $invalid } }
Check-Rejected { $verify.Invoke($package,(,[byte[]]@(1,2,3))) }
$damaged = $manifest.Clone()
$damaged[-1] = $damaged[-1] -bxor 1
Check-Rejected { Read-Package $damaged }
Check-Rejected { Read-Package ([byte[]]@(1,2,3)) }
Check-Rejected { Read-Package ([byte[]]::new(32769)) }
'PASS  Eksik veya değiştirilmiş EXE, değiştirilmiş imza, bozuk veya aşırı büyük güncelleme bilgisi reddedildi.'
if ($Live) {
    $static=[Reflection.BindingFlags]'Static,NonPublic'
    $source=[Threading.CancellationTokenSource]::new([timespan]::FromSeconds(40))
    try {
        $remote = $type.GetMethod('Read',$static).Invoke($null,@('current.p7m',32768,$source.Token))
        $online = Read-Package $remote
        $file = $type.GetMethod('Read',$static).Invoke($null,@('JosqueDPI-Setup.exe',16777216,$source.Token))
        $verify.Invoke($online,(,$file))
        if ([Convert]::ToBase64String($remote) -ne [Convert]::ToBase64String($manifest) -or $file.Length -ne $bytes.Length) {throw 'Canlı paket farklı.'}
        if ($type.GetMethod('Download',$static).Invoke($null,@($source.Token))) {throw 'Aynı sürüm tekrar önerildi.'}
        'PASS  Canlı güncelleme bilgisi, dağıtım indirmesi ve zaten güncel senaryosu'
    } finally { $source.Dispose() }
}
