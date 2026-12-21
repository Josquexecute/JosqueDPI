#Requires -Version 5.1
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$dir = Join-Path $env:ProgramData 'JosqueDPI'
$settings = [IO.File]::ReadAllText((Join-Path $dir 'settings.json')) | ConvertFrom-Json
if (-not $settings.Active -or -not $settings.Discord) { throw 'Bu kontrol için Discord yönlendirmesi açık olmalı.' }
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$hostnames = @('discord.com','gateway.discord.gg')
if ($settings.Roblox) { $hostnames += 'clientsettingscdn.roblox.com','games.roblox.com' }
foreach ($name in $hostnames) {
    $addresses = @([Net.Dns]::GetHostAddresses($name) | ForEach-Object IPAddressToString)
    if ($addresses.Count -ne 1 -or $addresses[0] -ne '127.53.53.53') { throw "$name yerel proxy üzerinden geçmiyor." }
}
$gateway = Invoke-RestMethod -Uri 'https://discord.com/api/v10/gateway' -TimeoutSec 12 -UseBasicParsing -MaximumRedirection 0
if (([uri]$gateway.url).Host -ne 'gateway.discord.gg') { throw 'Discord ağ geçidi adresi geçersiz.' }
$ws = [Net.WebSockets.ClientWebSocket]::new()
$limit = [Threading.CancellationTokenSource]::new(12000)
try {
    $null = $ws.ConnectAsync([uri]'wss://gateway.discord.gg/?v=10&encoding=json',$limit.Token).GetAwaiter().GetResult()
    $buffer = [byte[]]::new(8192)
    $n = 0
    do {
        if ($n -ge $buffer.Length) { throw 'Beklenmeyen WebSocket iletisi.' }
        $read = $ws.ReceiveAsync([ArraySegment[byte]]::new($buffer,$n,$buffer.Length-$n),$limit.Token).GetAwaiter().GetResult()
        $n += $read.Count
    } until ($read.EndOfMessage)
    $hello = [Text.Encoding]::UTF8.GetString($buffer,0,$n) | ConvertFrom-Json
    if ($hello.op -ne 10 -or $hello.d.heartbeat_interval -le 0) { throw 'Discord HELLO doğrulanamadı.' }
    $null = $ws.CloseOutputAsync([Net.WebSockets.WebSocketCloseStatus]::NormalClosure,'Test',$limit.Token).GetAwaiter().GetResult()
    'PASS  Discord API ve WebSocket HELLO'
} finally { $ws.Dispose(); $limit.Dispose() }
if (-not $settings.Roblox) { 'SKIP  Hazır Roblox profili etkin değil.'; return }
$version = Invoke-RestMethod -Uri 'https://clientsettingscdn.roblox.com/v2/client-version/WindowsPlayer' -TimeoutSec 12 -UseBasicParsing -MaximumRedirection 0
$games = Invoke-RestMethod -Uri 'https://games.roblox.com/v1/games?universeIds=65241' -TimeoutSec 12 -UseBasicParsing -MaximumRedirection 0
if (-not $version.clientVersionUpload -or $games.data[0].id -ne 65241) { throw 'Roblox sürüm veya oyun bilgisi alınamadı.' }
'PASS  Roblox Windows istemci sürümü ve herkese açık oyun bilgisi'
