#Requires -Version 5.1
[CmdletBinding()]param()
$ErrorActionPreference='Stop'
$root = Split-Path -Parent $PSScriptRoot
$target = Join-Path $root ('.local\network-smoke-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($target)
$compiler = Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'csc.exe'
$source = Get-ChildItem -LiteralPath (Join-Path $root 'Engine') -File -Filter '*.cs' | ForEach-Object {
    if ($_.Name -ne 'Routes.cs') { $_.FullName }
    else {
        $route = Join-Path $target $_.Name
        [IO.File]::WriteAllText($route, [IO.File]::ReadAllText($_.FullName).Replace('"127.53.53.53"','"127.53.53.54"'), [Text.Encoding]::UTF8)
        $route
    }
}
$exe = Join-Path $target 'JosqueDPI.dll'
& $compiler /nologo /target:library /optimize+ /warnaserror+ /reference:System.ServiceProcess.dll /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll /reference:System.Management.dll "/out:$exe" @source
if ($LASTEXITCODE) { throw 'Test motoru derlenemedi.' }
[void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
$cfg=[Settings]::NewInstallation($true,$false)
$cfg.Roblox=$true
$loop=[JosqueRoutes]::Address
if($loop -ne '127.53.53.54'){throw 'Test adresi hatalı'}
try {
    [void][JosqueProxy]::Start($cfg,"$target\test.log",$null)
    $udp=[Net.Sockets.UdpClient]::new()
    try {
        $udp.Client.ReceiveTimeout=2000
        $udp.Connect($loop,53)
        [byte[]]$query=@(54,57,1,0,0,1,0,0,0,0,0,0,7)+[Text.Encoding]::ASCII.GetBytes('discord')+@(3,99,111,109,0,0,1,0,1)
        [void]$udp.Send($query,$query.Length)
        $from=[Net.IPEndPoint]::new([Net.IPAddress]::Any,0)
        $answer=$udp.Receive([ref]$from)
        $addr=$answer[-4..-1] -join '.'
        if ($addr -ne $loop -or $from.Address.IPAddressToString -ne $loop -or $answer[0] -ne 54 -or $answer[1] -ne 57) {throw 'DNS yanıtı geçersiz'}
        "PASS  Yerel UDP DNS yanıtı $addr"
    } finally { $udp.Dispose() }
    foreach($channel in 'app','phoenix'){
        $url="https://updates.discord.com/distributions/$channel/manifests/latest?install_id=0&channel=stable&platform=win&arch=x64"
        foreach($protocol in 'default','1.2'){
            $extra=@()
            if($protocol -eq '1.2'){$extra=@('--tlsv1.2','--tls-max','1.2')}
            $manifest = & "$env:windir\System32\curl.exe" --disable @extra --noproxy '*' --resolve "updates.discord.com:443:$loop" --connect-timeout 10 --max-time 18 -fsS $url
            if($LASTEXITCODE){throw "Update request failed $channel $protocol"}
            $full=($manifest | ConvertFrom-Json).full
            if(!$full.host_version -or $full.url -notlike 'https://*'){throw "Update manifest invalid $channel $protocol"}
            "PASS  Discord $channel manifest TLS $protocol"
        }
    }
    foreach($domain in $cfg.CheckHosts()){
        $url = if ($domain -eq 'discord.com') { "https://$domain/api/v10/gateway" } else { "https://$domain/" }
        $status = & "$env:windir\System32\curl.exe" --disable --noproxy '*' --resolve "$($domain):443:$loop" --connect-timeout 10 --max-time 18 -sS -o NUL -w '%{http_code} %{remote_ip}' $url
        if ($LASTEXITCODE -or $status -notlike "??? $loop" -or $status -like '000*') {throw "HTTPS $domain $status"}
        "PASS  $domain HTTP $status"
    }
} finally { [JosqueProxy]::Stop() }
if((Get-NetTCPConnection -LocalAddress 127.53.53.54 -State Listen -ErrorAction SilentlyContinue) -or (Get-NetUDPEndpoint -LocalAddress $loop -LocalPort 53 -ErrorAction SilentlyContinue)) {throw 'Kapalı olmalı'}
'PASS  Bağımsız motor kapandı'
