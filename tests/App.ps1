#Requires -Version 5.1
[CmdletBinding()]
param([string]$Executable = (Join-Path $env:ProgramFiles 'JosqueDPI\JosqueDPI.exe'))
$ErrorActionPreference = 'Stop'
$compiler = Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'csc.exe'
$workspace = Join-Path (Split-Path $PSScriptRoot -Parent) '.local'
$dir = Join-Path $workspace ('Test Uygulama ' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($dir)
$client = Join-Path $dir 'Test İstemcisi.exe'
& $compiler /nologo /target:winexe "/out:$client" (Join-Path $PSScriptRoot 'AppProbe.cs')
if ($LASTEXITCODE -ne 0) { throw 'Uygulama test istemcisi derlenemedi.' }
$result = Join-Path $dir 'result.txt'
$portFile = Join-Path $dir 'port.txt'
function Wait-Probe([string]$File) {
    $watch = [IO.FileSystemWatcher]::new($dir,'*.txt')
    $wait = [Diagnostics.Stopwatch]::StartNew()
    try {
        while (-not [IO.File]::Exists($File) -and -not [IO.File]::Exists($result) -and $wait.ElapsedMilliseconds -lt 24000) {
            [void]$watch.WaitForChanged('Created,Changed', [Math]::Max(1,24000 - [int]$wait.ElapsedMilliseconds))
        }
    } finally { $watch.Dispose() }
    if ([IO.File]::Exists($result) -and ([IO.File]::ReadAllText($result) -ne 'PASS')) { throw [IO.File]::ReadAllText($result) }
    if (-not [IO.File]::Exists($File)) { throw "Test dosyası oluşturulamadı. $File" }
}

$process = Start-Process -FilePath $Executable -ArgumentList ('--app "' + $client + '"') -WindowStyle Hidden -PassThru
try {
    Wait-Probe $portFile
    $port = [int][IO.File]::ReadAllText($portFile)
    $socket = [Net.Sockets.TcpClient]::new()
    try {
        $socket.ReceiveTimeout = 2500
        $socket.Connect('127.0.0.1',$port)
        $stream = $socket.GetStream()
        $data = [Text.Encoding]::ASCII.GetBytes("CONNECT example.com:443 HTTP/1.1`r`nHost: example.com:443`r`n`r`n")
        try {
            $stream.Write($data,0,$data.Length)
            if ($stream.ReadByte() -ge 0) { throw 'İlgisiz bir işlem proxy bağlantısı kurabildi.' }
        } catch [IO.IOException] {
            if ($_.Exception.GetBaseException().SocketErrorCode -notin 'ConnectionReset','ConnectionAborted') { throw }
        }
    } finally { $socket.Dispose() }
    [IO.File]::WriteAllText((Join-Path $dir 'completed'),'ok')
    Wait-Probe $result
    if (-not $process.WaitForExit(3000) -or $process.ExitCode -ne 0) { throw 'Başlatıcı beklenmeyen kodla çıktı.' }
    if (Get-NetTCPConnection -State Listen -LocalAddress 127.0.0.1 -LocalPort $port -ErrorAction SilentlyContinue) {
        throw 'Uygulama kapandıktan sonra proxy portu hala açık.'
    }
    'PASS  Sınırlı yetki, ana uygulama, alt işlem (HTTP 200), yabancı işlem reddi ve port kapanışı'
} finally { $process.Dispose() }
