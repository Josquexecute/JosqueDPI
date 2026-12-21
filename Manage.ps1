#Requires -Version 5.1
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidateSet('Install','Apply','Repair','Uninstall')][string]$Action,
    [switch]$AcceptTerms, [switch]$UseHosts, [switch]$StartPaused,
    [string]$Configuration, [ValidatePattern('^[A-Fa-f0-9]{64}$')][string]$Expected,
    [switch]$ConfirmRemoval, [switch]$Interactive
)
$ErrorActionPreference = 'Stop'
$InstallDir = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'JosqueDPI'
$DataDir = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'JosqueDPI'
$RuntimeDir = Join-Path $DataDir 'Engine'
$BackupDir = Join-Path $DataDir 'Backup'
$SettingsFile = Join-Path $DataDir 'settings.json'
$Exe = Join-Path $InstallDir 'JosqueDPI.exe'
$ServiceCommand = '"' + $Exe + '" --service'
$UninstallKey = 'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\JosqueDPI'
$Shortcut = Join-Path ([Environment]::GetFolderPath('CommonPrograms')) 'JosqueDPI.lnk'
$Utf8 = [Text.UTF8Encoding]::new($false)
$Files = @('JosqueDPI.exe','Routing.ps1','Manage.ps1','JosqueDPI.ps1','Dashboard.xaml','LICENSE','KULLANIM-KOSULLARI.txt')
$Controller = Join-Path ([Environment]::SystemDirectory) 'sc.exe'
$Installing = $Action -eq 'Install'
$SourceExe = if ($Installing) { Join-Path $PSScriptRoot 'bin\JosqueDPI.exe' } else { $Exe }

function Assert-ProtectedDirectory([string]$Path) {
    $item = Get-Item -LiteralPath $Path -Force
    if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Güvenli bir klasör bekleniyor. $Path"
    }
    $acl = Get-Acl -LiteralPath $Path
    $adminOwners = @('S-1-5-32-544','S-1-5-18')
    if ($acl.GetOwner([Security.Principal.SecurityIdentifier]).Value -notin $adminOwners) { throw "Klasör sahibi doğrulanamadı. $Path" }
    foreach ($rule in $acl.GetAccessRules($true,$true,[Security.Principal.SecurityIdentifier])) {
        if ($rule.AccessControlType -eq 'Allow' -and $rule.IdentityReference.Value -notin $adminOwners -and
            ($rule.FileSystemRights -band [Security.AccessControl.FileSystemRights]'Write,Delete,DeleteSubdirectoriesAndFiles,ChangePermissions,TakeOwnership')) {
            throw "Beklenmeyen yazma izni. $Path"
        }
    }
}

function New-ProtectedDirectory([string]$Path,[string]$ExtraAccess) {
    $access = New-Object Security.AccessControl.DirectorySecurity
    $access.SetSecurityDescriptorSddlForm('O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)' + $ExtraAccess)
    [void][IO.Directory]::CreateDirectory($Path,$access)
}

function Write-Settings([string]$Json) {
    $stage = Join-Path $DataDir ('pending-' + [guid]::NewGuid().ToString('N'))
    [IO.File]::WriteAllText($stage, $Json, $Utf8)
    if ([IO.File]::Exists($SettingsFile)) { [IO.File]::Replace($stage,$SettingsFile,(Join-Path $BackupDir 'settings.previous.json')) }
    else { [IO.File]::Move($stage,$SettingsFile) }
}

function Install-JosqueService {
    $params = @{
        Name='JosqueDPI'; DisplayName='JosqueDPI'; PathName=$ServiceCommand
        ServiceType=[byte]16; ErrorControl=[byte]1; StartMode='Manual'
        StartName='NT AUTHORITY\LocalService'; DesktopInteract=$false
    }
    $create = Invoke-CimMethod -ClassName Win32_Service -MethodName Create -Arguments $params
    if ($create.ReturnValue -ne 0) { throw "Hizmet oluşturulamadı. Windows kodu $($create.ReturnValue)." }
    $script:Created = $true
    & $Controller description JosqueDPI 'Seçilen adresler için yerel HTTPS bağlantısı ve şifreli DNS.' | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Hizmet açıklaması kaydedilemedi.' }
    & $Controller failure JosqueDPI reset= 86400 actions= restart/3000/restart/10000/restart/30000 | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Hizmet kurtarma ayarları yapılamadı.' }
}

function Remove-JosqueService {
    & $Controller delete JosqueDPI | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Windows hizmeti kaldırılamadı.' }
}

function Set-JosqueRegistration {
    $link = (New-Object -ComObject WScript.Shell).CreateShortcut($Shortcut)
    $link.TargetPath = $Exe
    $link.WorkingDirectory = $InstallDir
    $link.Description = 'JosqueDPI bağlantı merkezi'
    $link.Save()
    [void](New-Item -Path $UninstallKey -Force)
    $values = @{DisplayName='JosqueDPI';DisplayIcon=$Exe;Publisher='Josquexecute';DisplayVersion=[JosqueProxy]::Version
        InstallLocation=$InstallDir;UninstallString='"' + $Exe + '" --uninstall'}
    foreach ($key in $values.Keys) {
        [void](New-ItemProperty -LiteralPath $UninstallKey -Name $key -PropertyType String -Value $values[$key] -Force)
    }
}

function Remove-JosqueRegistration {
    if (Test-Path -LiteralPath $Shortcut) {
        $link = (New-Object -ComObject WScript.Shell).CreateShortcut($Shortcut)
        if ($link.TargetPath -eq $Exe) { Remove-Item -LiteralPath $Shortcut -Force }
    }
    if (Test-Path -LiteralPath $UninstallKey) {
        $entry = Get-ItemProperty -LiteralPath $UninstallKey
        if ($entry.InstallLocation -eq $InstallDir) { Remove-Item -LiteralPath $UninstallKey }
    }
}

function Copy-JosqueFiles([string]$From, [string]$To, [switch]$SourceTree) {
    foreach ($name in $Files) {
        $src = if ($SourceTree -and $name -eq 'JosqueDPI.exe') { $SourceExe } else { Join-Path $From $name }
        $dst = Join-Path $To $name
        $hash = (Get-FileHash -LiteralPath $src).Hash
        if ([IO.File]::Exists($dst) -and $hash -eq (Get-FileHash -LiteralPath $dst).Hash) { continue }
        [IO.File]::Copy($src,$dst,$true)
        if ($hash -ne (Get-FileHash -LiteralPath $dst).Hash) {
            throw "Dosya kopyalanamadı. $name"
        }
    }
}

function Remove-JosqueFiles {
    foreach ($name in $Files) {
        $path = Join-Path $InstallDir $name
        if ([IO.File]::Exists($path)) { [IO.File]::Delete($path) }
    }
    if ([IO.Directory]::Exists($InstallDir) -and -not @(Get-ChildItem -LiteralPath $InstallDir -Force).Count) {
        [IO.Directory]::Delete($InstallDir)
    }
}

function Start-JosqueRouting($Config) {
    if ($Config.Active) {
        Set-Service -Name JosqueDPI -StartupType Automatic
        Start-Service -Name JosqueDPI -ErrorAction Stop
        $service = Get-CimInstance Win32_Service -Filter "Name='JosqueDPI'"
        $tcp = Get-NetTCPConnection -LocalAddress $ProxyAddress -LocalPort 443 -State Listen -ErrorAction Stop
        $udp = Get-NetUDPEndpoint -LocalAddress $ProxyAddress -LocalPort 53 -ErrorAction Stop
        if ($service.ProcessId -eq 0 -or $tcp.OwningProcess -ne $service.ProcessId -or $udp.OwningProcess -ne $service.ProcessId) {
            throw 'Yerel uç noktalar JosqueDPI hizmetine ait değil.'
        }
        Add-JosqueRules $Config
    } else {
        Set-Service -Name JosqueDPI -StartupType Manual
        Clear-DnsClientCache -ErrorAction Stop
    }
}

function Stop-JosqueRouting {
    Remove-JosqueRules
    Clear-DnsClientCache -ErrorAction Stop
    $processId = (Get-CimInstance Win32_Service -Filter "Name='JosqueDPI'").ProcessId
    $worker = if ($processId) { Get-Process -Id $processId -ErrorAction SilentlyContinue }
    try {
        if ($worker) { [void]$worker.Handle }
        Stop-Service -Name JosqueDPI -ErrorAction Stop
        if ($worker -and -not $worker.WaitForExit(8000)) {
            throw 'Hizmet dosyayı serbest bırakmadı. Kısa bir süre sonra yeniden deneyin.'
        }
    } finally { if ($worker) { $worker.Dispose() } }
}

function Assert-FreePorts {
    $tcp = [Net.Sockets.TcpListener]::new([Net.IPAddress]::Parse($ProxyAddress),443)
    $udp = [Net.Sockets.UdpClient]::new()
    try {
        $tcp.ExclusiveAddressUse = $true
        $tcp.Start()
        $udp.ExclusiveAddressUse = $true
        $udp.Client.Bind([Net.IPEndPoint]::new([Net.IPAddress]::Parse($ProxyAddress),53))
    } catch { throw "$ProxyAddress üzerinde TCP 443 veya UDP 53 kullanılıyor. Diğer programlara dokunulmadı." }
    finally { $tcp.Stop(); $udp.Dispose() }
}

function Invoke-JosqueChange {
    if ($Installing -and -not $AcceptTerms) { throw 'Kurulum için kullanım koşullarını okuyup onaylayın.' }
    $admin = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
    if (-not $admin.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) { throw 'Bu işlem yönetici izni gerektirir.' }
    if ([Environment]::Is64BitOperatingSystem -and -not [Environment]::Is64BitProcess) { throw '64 bit Windows PowerShell kullanın.' }
    if ([Environment]::OSVersion.Version.Build -lt 17763) { throw 'Windows 10 1809 veya daha yeni bir sürüm gerekiyor.' }
    if ($Action -eq 'Uninstall' -and $ConfirmRemoval) {
        Add-Type -AssemblyName PresentationFramework
        if ([Windows.MessageBox]::Show("JosqueDPI hizmeti, DNS kuralları ve kurulum dosyaları kaldırılsın mı? Güvenlik yedekleri korunacak.",'JosqueDPI','YesNo','Question','No') -ne 'Yes') { return }
    }
    $existing = Get-CimInstance Win32_Service -Filter "Name='JosqueDPI'" -ErrorAction Stop
    if ($existing -and ($existing.PathName -ne $ServiceCommand -or $existing.StartName -ne 'NT AUTHORITY\LocalService')) {
        throw 'Aynı isimde farklı bir hizmet var. İşlem yapılmadı.'
    }
    if (-not $existing -and -not $Installing) { throw 'Önce kurulum yapın.' }
    if ($existing) { Assert-ProtectedDirectory $InstallDir }
    if ($Installing) {
        foreach ($name in $Files) {
            $path = if ($name -eq 'JosqueDPI.exe') { $SourceExe } else { Join-Path $PSScriptRoot $name }
            if (-not [IO.File]::Exists($path)) { throw "Kurulum dosyası eksik. $name" }
        }
        if (-not $existing -and ((Test-Path -LiteralPath $InstallDir) -or (Test-Path -LiteralPath $Shortcut) -or (Test-Path -LiteralPath $UninstallKey))) {
            throw 'Aynı isimde farklı bir kurulum, dizin veya kısayol var.'
        }
    }
    if (Test-Path -LiteralPath $DataDir) { Assert-ProtectedDirectory $DataDir }
    [void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes($SourceExe))
    . (Join-Path $PSScriptRoot 'Routing.ps1')
    $next = $null
    $previous = $null
    $saved = $null
    if ($existing) {
        $saved = [IO.File]::ReadAllText($SettingsFile)
        $previous = [Settings]::Parse($saved)
    }
    if ($Action -eq 'Apply') {
        if ($Expected -ne (Get-FileHash -LiteralPath $SettingsFile).Hash) {
            throw 'Ayarlar başka bir pencerede değişti. JosqueDPI penceresini yeniden açın.'
        }
        $next = [Settings]::Parse($Utf8.GetString([Convert]::FromBase64String($Configuration)))
        if ($next.Hosts -and -not $previous.Hosts -and -not $UseHosts) { throw 'hosts için ayrıca onay verin.' }
    } elseif ($Action -ne 'Uninstall') {
        if ($existing) { $next = [Settings]::Parse($saved) }
        else {
            $next = [Settings]::Parse('{"Discord":true,"Roblox":true,"Active":true,"Mode":"auto","Hosts":false,"Sites":[]}')
            $next.Hosts = [bool]$UseHosts
            $next.Active = -not $StartPaused
        }
    }

    Assert-JosqueRules $previous $next
    if ($next -and $next.Active -and (!$existing -or $existing.State -ne 'Running')) { Assert-FreePorts }
    $before = if (Test-Path -LiteralPath $HostsPath) { $HostsEncoding.GetString([IO.File]::ReadAllBytes($HostsPath)) } else { '' }
    $after = Get-JosqueHostsUpdate $before $previous $next
    $touchHosts = -not [string]::Equals($before,$after,[StringComparison]::Ordinal)
    if ($touchHosts -and -not (Test-Path -LiteralPath $HostsPath)) { throw 'hosts dosyası mevcut değil.' }

    $read = '(A;OICI;0x1200a9;;;BU)(A;OICI;0x1200a9;;;LS)'
    if (-not (Test-Path -LiteralPath $DataDir)) { New-ProtectedDirectory $DataDir $read }
    Assert-ProtectedDirectory $DataDir
    if (-not (Test-Path -LiteralPath $BackupDir)) { New-ProtectedDirectory $BackupDir '' }
    Assert-ProtectedDirectory $BackupDir
    if (-not (Test-Path -LiteralPath $RuntimeDir)) { New-ProtectedDirectory $RuntimeDir '(A;OICI;0x1200a9;;;BU)(A;OICI;0x1301bf;;;LS)' }
    if ((Get-Item -LiteralPath $RuntimeDir -Force).Attributes -band [IO.FileAttributes]::ReparsePoint) { throw 'Geçersiz günlük dizini.' }
    $fileBackup = $null
    $script:Created = $false
    $changedHosts = $false
    $newDir = $false
    $changedFiles = $false
    if ($existing -and ($Installing -or -not $next)) {
        $activeApps = @(Get-CimInstance Win32_Process -Filter "Name='JosqueDPI.exe'" | Where-Object {
            $_.ExecutablePath -eq $Exe -and $_.ProcessId -ne $existing.ProcessId })
        if ($activeApps.Count) { throw 'JosqueDPI üzerinden başlatılan uygulamaları kapatıp tekrar deneyin.' }
        $fileBackup = Join-Path $BackupDir ('files-' + [guid]::NewGuid().ToString('N'))
        New-ProtectedDirectory $fileBackup ''
        Copy-JosqueFiles $InstallDir $fileBackup
    }
    try {
        if ($existing) { Stop-JosqueRouting }
        if ($Installing) {
            if (-not $existing) {
                New-ProtectedDirectory $InstallDir $read
                Assert-ProtectedDirectory $InstallDir
                $newDir = $true
            }
            $changedFiles = $true
            Copy-JosqueFiles $PSScriptRoot $InstallDir -SourceTree
            if (-not $existing) { Install-JosqueService }
        }
        if ($touchHosts) {
            Set-JosqueHosts $before $after
            $changedHosts = $true
        }
        if ($next) {
            Write-Settings $next.ToJson()
            Start-JosqueRouting $next
            if ($Installing) { Set-JosqueRegistration }
        } else {
            Remove-JosqueRegistration
            $changedFiles = $true
            Remove-JosqueFiles
            [IO.File]::Move($SettingsFile,(Join-Path $BackupDir ('removed-' + [guid]::NewGuid().ToString('N') + '.json')))
            Remove-JosqueService
            Clear-DnsClientCache -ErrorAction SilentlyContinue
        }
    } catch {
        $reason = $_.Exception.Message
        try {
            if ($script:Created -or $existing) { Stop-JosqueRouting }
            if ($changedHosts) { Set-JosqueHosts $after $before }
            if ($existing) {
                if ($changedFiles -and $fileBackup) {
                    if (-not (Test-Path -LiteralPath $InstallDir)) { New-ProtectedDirectory $InstallDir $read }
                    Copy-JosqueFiles $fileBackup $InstallDir
                    Set-JosqueRegistration
                }
                Write-Settings $saved
                Start-JosqueRouting $previous
            } else {
                if ($script:Created) { Remove-JosqueService }
                if ($newDir) { Remove-JosqueRegistration; Remove-JosqueFiles }
                if ([IO.File]::Exists($SettingsFile)) { [IO.File]::Delete($SettingsFile) }
            }
        } catch { throw "$reason Geri alma tamamlanamadı. $($_.Exception.Message) Yedek: $BackupDir" }
        throw "$reason Değişiklikler geri alındı."
    }
    if ($fileBackup) {
        try {
            foreach ($name in $Files) { [IO.File]::Delete((Join-Path $fileBackup $name)) }
            [IO.Directory]::Delete($fileBackup)
        } catch { Write-Warning "İşlem tamamlandı. Önceki kurulumun yedeği korundu. $fileBackup" }
    }
    Write-Output "JosqueDPI  $Action  tamamlandı."
}

$lock = [Threading.Mutex]::new($false,'Global\JosqueDPI.Configuration.6bf59446')
$held = $false
try {
    try { $held = $lock.WaitOne(0) } catch [Threading.AbandonedMutexException] { $held = $true }
    if (-not $held) { throw 'Başka bir JosqueDPI işlemi devam ediyor.' }
    Invoke-JosqueChange
} catch {
    if ($Interactive -or $ConfirmRemoval) {
        Add-Type -AssemblyName PresentationFramework
        [void][Windows.MessageBox]::Show($_.Exception.Message,'JosqueDPI','OK','Error')
        exit 1
    }
    throw
} finally {
    if ($held) { $lock.ReleaseMutex() }
    $lock.Dispose()
}
