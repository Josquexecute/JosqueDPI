#Requires -Version 5.1
[CmdletBinding()]
param(
    [ValidateSet('Baseline','Isolated','Installed')][string]$Scope = 'Installed',
    [ValidateRange(1,20)][int]$Repeat = 1,
    [string]$OutputPath
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$exe = if ($Scope -eq 'Installed') { Join-Path $env:ProgramFiles 'JosqueDPI\JosqueDPI.exe' } else { Join-Path $root 'bin\JosqueDPI.exe' }
[void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes($exe))
$config = if ($Scope -eq 'Installed') { [IO.File]::ReadAllText((Join-Path $env:ProgramData 'JosqueDPI\settings.json')) } else {
    '{"Discord":true,"Roblox":true,"Active":true,"Hosts":false,"Mode":"auto","Sites":[]}'
}
$settings = [Settings]::Parse($config)
$local = [JosqueRoutes]::Address
if ($Scope -eq 'Installed' -and -not $settings.Active) { throw 'Önce JosqueDPI yönlendirmesini başlatın.' }
$outside = @('www.iana.org','www.microsoft.com','www.mozilla.org') | Where-Object { -not [JosqueRoutes]::Matches($_,$settings.Namespaces()) } | Select-Object -First 1
if (-not $outside) { throw 'Kontrol için yönlendirilmemiş bir adres gerekiyor.' }
$destinations = @($settings.CheckHosts()) + $outside
$rows = [Collections.Generic.List[object]]::new()
$isolated = $Scope -eq 'Isolated'
$curl = Join-Path ([Environment]::SystemDirectory) 'curl.exe'
if (-not (Test-Path -LiteralPath $curl)) { throw 'curl.exe bulunamadı.' }
try {
    if ($isolated) {
        $log = Join-Path $root '.local\test.log'
        [void][IO.Directory]::CreateDirectory((Split-Path $log))
        [void][JosqueProxy]::Start($settings,$log,$null)
        $answer = Resolve-DnsName -Name 'discord.com' -Type A -Server $local -DnsOnly -NoHostsFile -QuickTimeout -ErrorAction Stop
        if ($answer.IPAddress -notcontains $local) { throw 'Yerel DNS döngü adresi vermedi.' }
    }
    foreach ($round in 1..$Repeat) {
        for ($start=0; $start -lt $destinations.Count; $start+=8) {
            $jobs = foreach ($target in $destinations[$start..([Math]::Min($start+7,$destinations.Count-1))]) {
                $selected = $target -ne $outside
                $override = if ($isolated -and $selected) { "--resolve ${target}:443:$local" } else { '' }
                $uri = if ($target -eq 'discord.com') { "https://$target/api/v10/gateway" } else { "https://$target/" }
                $info = New-Object Diagnostics.ProcessStartInfo
                $info.FileName = $curl
                $info.Arguments = '--disable --noproxy "*" --silent --show-error -o NUL -w "%{http_code} %{time_total} %{remote_ip}" --connect-timeout 12 --max-time 20 ' + $override + ' ' + $uri
                $info.CreateNoWindow = $true
                $info.UseShellExecute = $false
                $info.RedirectStandardOutput = $true
                $info.RedirectStandardError = $true
                [pscustomobject]@{Target=$target; Selected=$selected; Process=[Diagnostics.Process]::Start($info)}
            }
            foreach ($j in $jobs) {
                $proc = $j.Process
                try {
                    if (-not $proc.WaitForExit(25000)) { throw "İstek süresi aşıldı. $($j.Target)" }
                    $result = $proc.StandardOutput.ReadToEnd().Trim().Split(' ')
                    $status = [int]$result[0]
                    $localConnection = $result.Length -gt 2 -and $result[2] -eq $local
                    $ms = [int]([double]::Parse($result[1],[Globalization.CultureInfo]::InvariantCulture)*1000)
                    $tls = $proc.ExitCode -eq 0 -and $status -ge 100 -and $status -le 599
                    $routing = $localConnection -eq ($Scope -ne 'Baseline' -and $j.Selected)
                    $rows.Add([pscustomobject]@{ Round=$round; Host=$j.Target; Local=$localConnection; TLS=$tls; HTTP=$status; Ms=$ms; Exit=$proc.ExitCode; Route=$routing })
                } finally { $proc.Dispose() }
            }
        }
    }
} finally { if ($isolated) { [JosqueProxy]::Stop() } }
$rows | Format-Table -AutoSize
if ($OutputPath) { $rows | Export-Csv -LiteralPath $OutputPath -NoTypeInformation -Encoding UTF8 }
if ($Scope -eq 'Baseline' -and @($rows | Where-Object Local).Count) { throw 'Doğrudan ölçüm için önce JosqueDPI yönlendirmesini durdurun.' }
if ($Scope -ne 'Baseline' -and @($rows | Where-Object { -not $_.TLS -or -not $_.Route }).Count) { throw 'En az bir TLS ya da yönlendirme kontrolü başarısız.' }
