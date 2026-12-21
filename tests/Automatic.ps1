#Requires -Version 5.1
#Requires -RunAsAdministrator
[CmdletBinding()]
param([switch]$Installed,[switch]$EnableDriver)
$ErrorActionPreference = 'Stop'
if (!$EnableDriver) { throw 'Bu test, kurulu ve onaylı WinDivert gerektirir. Testi başlatmak için -EnableDriver kullanın.' }
if (Get-Service -Name 'JosqueDPIApps','WinDivert' -ErrorAction SilentlyContinue) {throw 'WinDivert veya otomatik yönlendirme zaten kurulu. Çalışan hizmetler değiştirilmedi.'}
$root=Split-Path $PSScriptRoot -Parent
$folder=Join-Path $root ('.local\route-test-'+[guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($folder)
$exe=if($Installed){Join-Path $env:ProgramFiles 'JosqueDPI\JosqueDPI.exe'}else{Join-Path $root 'bin\JosqueDPI.exe'}
$assembly=[Reflection.Assembly]::LoadFrom($exe)
$flags=[Reflection.BindingFlags]'NonPublic,Public,Instance,Static'
$portProbe=[Net.Sockets.TcpListener]::new([Net.IPAddress]::Loopback,0)
$portProbe.Start()
$port=$portProbe.LocalEndpoint.Port
$portProbe.Stop()
$selected=Join-Path $folder 'İkinci test.exe'
$control=Join-Path $folder 'Birinci test.exe'
$source=Join-Path ([Environment]::SystemDirectory) 'curl.exe'
foreach($path in $selected,$control){[IO.File]::Copy($source,$path)}
$table=$null
$router=$null
try {
    $table=[Activator]::CreateInstance($assembly.GetType('RouteTable',$true),$true)
    $lookup=$table.GetType().GetMethod('Destination',$flags).CreateDelegate([Func[Net.IPEndPoint,Net.IPAddress]],$table)
    $assembly.GetType('JosqueProxy',$true).GetMethod('StartAutomatic',$flags).Invoke($null,@([int]$port,$lookup))
    $rules=$assembly.GetType('AppRules',$true).GetMethod('ForUser',$flags).Invoke($null,(,[string[]]@($selected)))
    $match=$rules.GetType().GetMethod('Matches',$flags).CreateDelegate([Func[int,bool]],$rules)
    $type=$assembly.GetType('PacketRouter',$true)
    $router=$type.GetConstructors($flags)[0].Invoke(@($table,[int]$port,$match))
    $counter=$type.GetField('Connections',$flags)
    foreach($family in '-4','-6') {
        if ($family -eq '-6' -and !(Get-NetRoute -DestinationPrefix '::/0' -ErrorAction SilentlyContinue)) { 'SKIP  No IPv6 route'; continue }
        foreach($client in $control,$selected,$selected,$control){
            $before=$counter.GetValue($router)
            $response=& $client --disable $family --noproxy '*' --connect-timeout 10 --max-time 20 --silent --show-error --output NUL --write-out '%{http_code}' https://example.com/
            $routed=$counter.GetValue($router)-gt $before
            if ($LASTEXITCODE -or $response -ne '200' -or $routed -ne ($client -eq $selected)) {throw "Unexpected result $family selected=$($client -eq $selected), routed=$routed HTTP=$response"}
            "PASS  $family selected=$($client -eq $selected), routed=$routed HTTP=$response"
        }
    }
    if($type.GetField('Failed',$flags).GetValue($router)){throw 'Driver failed.'}
} finally {
    if($router){
        $router.Dispose()
        $assembly.GetType('DivertDriver',$true).GetMethod('StopIfIdle',$flags).Invoke($null,@())
    }
    [JosqueProxy]::Stop()
    if($table){$table.Dispose()}
    foreach($path in $control,$selected){if(Test-Path -LiteralPath $path){Remove-Item -LiteralPath $path}}
    if(![IO.Directory]::GetFileSystemEntries($folder).Length){[IO.Directory]::Delete($folder)}
}
