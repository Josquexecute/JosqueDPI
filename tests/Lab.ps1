#Requires -Version 5.1
[CmdletBinding()]param([switch]$Network)
$ErrorActionPreference='Stop'
$root=Split-Path -Parent $PSScriptRoot
$local=[IO.Directory]::CreateDirectory((Join-Path $root '.local')).FullName
$run=Join-Path $local ('lab-'+[guid]::NewGuid().ToString('N'))
$report=Join-Path $local 'lab-result.json'
$results=[Collections.Generic.List[object]]::new()
$oldPath=$env:Path
$engine=Join-Path $PSHOME 'powershell.exe'

function Invoke-LabCase([string]$Name,[string]$Script,[string[]]$Options=@()) {
    $watch=[Diagnostics.Stopwatch]::StartNew()
    $lines=& $engine -NoProfile -NonInteractive -STA -File (Join-Path $run $Script) @Options
    $code=$LASTEXITCODE
    $results.Add([pscustomobject]@{test=$Name; exitCode=$code; ms=$watch.ElapsedMilliseconds})
    if($code -ne 0){throw "$Name failed ($code)"}
    $lines | Where-Object {$_ -match '^(PASS|LOAD |ok\s)'}
    "PASS  $Name ($($watch.ElapsedMilliseconds) ms)"
}

# Copy only build inputs. Each test process owns its scratch data beneath this unique root.
try {
    [void](New-Item -ItemType Directory -Path $run)
    $go=Join-Path $local 'go\bin'
    if(Test-Path -LiteralPath "$go\go.exe"){$env:Path=$go+';'+$oldPath}
    foreach($dir in 'Engine','Desktop','Administration','Fast','tests','windows'){
        $dest=New-Item -ItemType Directory -Path (Join-Path $run $dir)
        Get-ChildItem -LiteralPath (Join-Path $root $dir) -File |
            Where-Object { $_.Extension -in '.cs','.ps1','.go','.mod','.sum' -or
                $_.Name -in 'publisher.cer','current.p7m','JosqueDPI-Setup.exe' } |
            Copy-Item -Destination $dest.FullName
    }
    foreach($name in 'Build.ps1','Manage.ps1','Program.cs','App.manifest','JosqueDPI.ico','LICENSE',
            'Dashboard.xaml','English.tsv','TERMS.en.txt','KULLANIM-KOSULLARI.txt'){
        Copy-Item -LiteralPath (Join-Path $root $name) -Destination $run
    }
    Invoke-LabCase 'build' 'Build.ps1'
    Invoke-LabCase 'maintenance, scenarios and local WireGuard' 'Build.ps1' '-MaintenanceTests'
    Invoke-LabCase 'engine and setup' 'tests\Run.ps1'
    Invoke-LabCase 'panel' 'tests\Panel.ps1'
    Invoke-LabCase 'Turkish' 'tests\Experience.ps1'
    Invoke-LabCase 'English' 'tests\Experience.ps1' '-English'
    Invoke-LabCase 'tray and interrupted updates' 'tests\Tray.ps1'
    Invoke-LabCase 'signed distribution' 'tests\Updates.ps1'
    if($Network){Invoke-LabCase 'live site responses' 'tests\Isolated.ps1'}
    $complete=$true
} finally {
    $env:Path=$oldPath
    [ordered]@{utc=[DateTime]::UtcNow.ToString('o');complete=[bool]$complete;network=[bool]$Network;tests=$results} |
        ConvertTo-Json -Depth 4 | Set-Content -LiteralPath $report -Encoding UTF8
    "Report $report"
    $dir=Get-Item -LiteralPath $run -ErrorAction SilentlyContinue
    if($dir -and $dir.Parent.FullName -eq $local -and $dir.Name -match '^lab-[a-f0-9]{32}$' -and
        !($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)){
        Remove-Item -LiteralPath $dir.FullName -Recurse -Force
    }
}
