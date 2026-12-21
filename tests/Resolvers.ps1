#Requires -Version 5.1
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$binary = Join-Path $root 'bin\JosqueDPI.exe'
[void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes($binary))
$flags = [Reflection.BindingFlags]'Static,NonPublic'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$servers = [JosqueProxy].GetField('Resolvers',$flags).GetValue($null)
$method = [JosqueProxy].GetMethod('QueryOne',$flags)
$resolve = [JosqueProxy].GetMethod('Resolve',$flags)
$rows = foreach ($i in 0..($servers.Length-1)) {
    $elapsed = [Diagnostics.Stopwatch]::StartNew()
    $server = [uri]$servers[$i]
    $state = ''
    try {
        if ($server.Scheme -ne 'https') { throw 'Şifrelenmemiş DNS' }
        $ips = $method.Invoke($null, [object[]]@([int]$i,'discord.com',[int]1,[int]0))
        if (-not $ips.Length) { throw 'A yanıtı boş' }
        $state = 'OK'
    } catch { $state = $_.Exception.GetBaseException().Message }
    [pscustomobject]@{Resolver=$server.Host; State=$state; TimeMs=$elapsed.ElapsedMilliseconds }
}
$rows | Format-Table -AutoSize
$ok = @($rows | Where-Object State -eq 'OK')
"$($ok.Count) / $($rows.Count) DNS-over-HTTPS"
if (-not $ok.Count) { throw 'Bu ağda şifreli DNS sunucularına erişilemedi.' }
$copy = $servers.Clone()
try {
    foreach ($i in 0..2) { $servers[$i] = 'https://127.0.0.1:0/dns-query' }
    $sw = [Diagnostics.Stopwatch]::StartNew()
    $fallback = $resolve.Invoke($null,[object[]]@('www.roblox.com'))
    if (-not $fallback.Length) { throw 'İlk üç sunucu devre dışıyken DoH yanıtı alınamadı.' }
    "PASS  Birincil DNS grubu yokken diğer sunucularla çözümleme $($sw.ElapsedMilliseconds) ms"
    for($i=0; $i -lt $servers.Length; $i++) { $servers[$i] = 'https://127.0.0.1:0/dns-query' }
    $offline = $resolve.Invoke($null,[object[]]@('cdn.discordapp.com'))
    if ($offline) { throw 'Şifreli DNS yokken sonuç döndü.' }
    'PASS  Tüm DoH adresleri kapalıyken açık DNS veya sabit IP kullanılmadı.'
} finally { [Array]::Copy($copy,$servers,$servers.Length) }
if (-not $resolve.Invoke($null,[object[]]@('cdn.discordapp.com'))) { throw 'DNS geri geldiğinde toparlanamadı.' }
'PASS  DNS yeniden kullanılabilir olduğunda bağlantı düzeldi.'
