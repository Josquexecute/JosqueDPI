#Requires -Version 5.1
$RuleTag = 'JosqueDPI-6bf59446-5c18-4e5e-80fd-7ef89b328e94'
$HostsPath = Join-Path ([Environment]::SystemDirectory) 'drivers\etc\hosts'
$HostsEncoding = [Text.Encoding]::GetEncoding(28591)
$ProxyAddress = [JosqueRoutes]::Address

function Get-JosqueBlock($Config) {
    if (-not ($Config -and $Config.Active -and $Config.Hosts)) { return '' }
    $names = @($Config.Namespaces() | Where-Object { $_[0] -ne '.' }) + $Config.CheckHosts()
    $lines = @($names | Sort-Object -Unique | ForEach-Object { "$ProxyAddress`t$_" })
    return "`r`n# JosqueDPI BEGIN`r`n" + ($lines -join "`r`n") + "`r`n# JosqueDPI END`r`n"
}

function Get-JosqueHostsUpdate([string]$Text, $Previous, $Next) {
    $block = Get-JosqueBlock $Previous
    if ($block) {
        $start = $Text.IndexOf($block, [StringComparison]::Ordinal)
        if ($start -lt 0) { throw 'hosts bölümümüz sonradan değişmiş. Dosya korunuyor.' }
        $Text = $Text.Remove($start, $block.Length)
    }
    if ($Text -match '# JosqueDPI (BEGIN|END)') { throw 'hosts dosyasında başka bir JosqueDPI bölümü var.' }
    if ($Next -and $Next.Active) {
        $scopes = $Next.Namespaces()
        foreach ($line in ($Text -split '\r?\n')) {
            $fields = @(($line -split '#',2)[0].Trim() -split '\s+')
            for ($i = 1; $i -lt $fields.Count; $i++) {
                $name = $fields[$i].TrimEnd('.').ToLowerInvariant()
                if ([JosqueRoutes]::Matches($name, $scopes)) {
                    throw "hosts dosyasında $name için kayıt var. Mevcut kayıt değiştirilmeyecek."
                }
            }
        }
    }
    return $Text + (Get-JosqueBlock $Next)
}

function Set-JosqueHosts([string]$Before, [string]$After) {
    if ($Before -ceq $After) { return }
    $item = Get-Item -LiteralPath $HostsPath -Force
    if ($item.IsReadOnly -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $Before.Contains([char]0)) {
        throw 'hosts salt okunur, bağlantı veya desteklenmeyen kodlamada. Dosyaya dokunulmadı.'
    }
    $stream = [IO.File]::Open($HostsPath,'Open','ReadWrite','Read')
    try {
        $original = $HostsEncoding.GetBytes($Before)
        $data = New-Object byte[] $original.Length
        if ($stream.Length -ne $original.Length -or $stream.Read($data,0,$data.Length) -ne $original.Length -or
            -not [string]::Equals($Before, $HostsEncoding.GetString($data), [StringComparison]::Ordinal)) {
            throw 'hosts başka bir program tarafından değiştirildi. Yeniden deneyin.'
        }
        $backup = Join-Path $BackupDir ("hosts-{0}.bak" -f [guid]::NewGuid().ToString('N'))
        [IO.File]::WriteAllBytes($backup, $original)
        if (-not [string]::Equals($Before, $HostsEncoding.GetString([IO.File]::ReadAllBytes($backup)), [StringComparison]::Ordinal)) {
            throw 'hosts yedeği doğrulanamadı.'
        }
        $updated = $HostsEncoding.GetBytes($After)
        try {
            $stream.Position = 0
            $stream.Write($updated,0,$updated.Length)
            $stream.SetLength($updated.Length)
            $stream.Flush($true)
        } catch {
            $stream.Position = 0
            $stream.Write($original,0,$original.Length)
            $stream.SetLength($original.Length)
            $stream.Flush($true)
            throw
        }
    } finally { $stream.Dispose() }
}

function Test-JosqueOverlap([string]$Scope, [string[]]$Targets) {
    $zone = $Scope.Trim().ToLowerInvariant().TrimEnd('.')
    if (-not $zone) { return $true }
    if ([JosqueRoutes]::Matches($zone.TrimStart('.'), $Targets)) { return $true }
    if ($zone.StartsWith('.')) {
        foreach ($name in $Targets) {
            if ($name.TrimStart('.').EndsWith($zone,[StringComparison]::Ordinal)) { return $true }
        }
    }
    return $false
}

function Get-JosqueRules {
    @(Get-DnsClientNrptRule -ErrorAction Stop | Where-Object { $_.Comment -eq $RuleTag })
}

function Assert-JosqueRules($Old, $Next) {
    $ours = @(Get-JosqueRules)
    if ($ours.Count -gt 1 -or ($ours.Count -eq 1 -and
        (($ours[0].NameServers -join ',') -ne $ProxyAddress -or -not $Old -or
         (Compare-Object $Old.Namespaces() $ours[0].Namespace)))) {
        throw 'Mevcut DNS kuralı doğrulanamadı. Başka bir kuralın üzerine yazılmadı.'
    }
    if (-not ($Next -and $Next.Active)) { return }
    $targets = $Next.Namespaces()
    foreach ($rule in @(Get-DnsClientNrptRule -ErrorAction Stop | Where-Object { $_.Comment -ne $RuleTag })) {
        foreach ($zone in $rule.Namespace) {
            if (Test-JosqueOverlap $zone $targets) { throw 'Seçili adreslerden biri başka bir DNS ilkesinde. İlgili profili kapatın.' }
        }
    }
}

function Remove-JosqueRules {
    foreach ($rule in @(Get-JosqueRules)) {
        if (($rule.NameServers -join ',') -ne $ProxyAddress) { throw 'DNS kuralı değiştirilmiş.' }
        Remove-DnsClientNrptRule -Name $rule.Name -Force -ErrorAction Stop
    }
}

function Add-JosqueRules($Config) {
    $zones = $Config.Namespaces()
    Add-DnsClientNrptRule -Namespace $zones -NameServers $ProxyAddress -Comment $RuleTag -DisplayName 'JosqueDPI' -ErrorAction Stop
    Clear-DnsClientCache -ErrorAction Stop
    $effective = @(Get-DnsClientNrptPolicy -Effective -ErrorAction Stop |
        Where-Object { ($_.NameServers -join ',') -eq $ProxyAddress } | ForEach-Object Namespace)
    if (@($zones | Where-Object { $_ -notin $effective }).Count) { throw 'Windows DNS ilkesini etkinleştirmedi. Grup ilkelerini kontrol edin.' }
    $target = $Config.CheckHosts()[0]
    $addresses = @([Net.Dns]::GetHostAddresses($target) | ForEach-Object IPAddressToString)
    if ($ProxyAddress -notin $addresses) { throw "$target için yerel DNS doğrulanamadı." }
}
