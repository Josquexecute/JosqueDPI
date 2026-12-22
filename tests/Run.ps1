#Requires -Version 5.1
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$output = Join-Path $root '.local\test'
[void][IO.Directory]::CreateDirectory($output)
$compiler = Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'csc.exe'
$src = @(Get-ChildItem -LiteralPath (Join-Path $root 'Engine') -File -Filter '*.cs' | Sort-Object Name | ForEach-Object FullName)
foreach ($file in @(Get-ChildItem -LiteralPath $root,$PSScriptRoot -File -Filter '*.ps1')) {
    $errors = $null
    [void][Management.Automation.Language.Parser]::ParseFile($file.FullName,[ref]$null,[ref]$errors)
    if ($errors) { throw "$($file.Name)  $($errors[0])" }
}
$targets = if ([Environment]::Is64BitOperatingSystem) { @('x64','x86') } else { @('x86') }
foreach ($platform in $targets) {
    $runner = Join-Path $output "core-$platform.exe"
    & $compiler /nologo /target:exe /main:Core /optimize+ /warnaserror+ "/platform:$platform" /reference:System.Management.dll /reference:System.ServiceProcess.dll /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll "/out:$runner" @src (Join-Path $PSScriptRoot 'Core.cs') (Join-Path $PSScriptRoot 'Relay.cs')
    if ($LASTEXITCODE -ne 0) { throw 'Test kodu derlenemedi.' }
    & $runner
    if ($LASTEXITCODE -ne 0) { throw "$platform denetimleri başarısız." }
    if ($platform -eq 'x64') {
        & $runner --relay
        if ($LASTEXITCODE -ne 0) { throw 'Aktarım testi başarısız.' }
    }
}
$assembly = [Reflection.Assembly]::LoadFrom((Join-Path $root 'bin\JosqueDPI.exe'))
# Exercise the actual Windows provider without touching any DNS rules. For no matches it can
# return null instead of a result object containing an empty array.
$hostType=$assembly.GetType('WindowsHost',$true)
$static=[Reflection.BindingFlags]'NonPublic,Static'
$filter=[Action[Management.ManagementBaseObject]]{ param($query)
    $query['Name']=[string[]]@([guid]::NewGuid().ToString('B'))
}
$empty=$hostType.GetMethod('Request',$static).Invoke($null,@($false,'Get',$filter))
if($null -eq $empty -or $empty.Length -ne 0){throw 'Boş Windows DNS kuralı sorgusu'}
$reject=$false
try { $hostType.GetMethod('EnsureResult',$static).Invoke($null,(,$null)) }
catch { $reject=$_.Exception.GetBaseException() -is [IO.IOException] }
if(!$reject){throw 'Sonuçsuz yönetim işlemi başarı sayıldı.'}
'PASS  Gerçek Windows DNS sorgusunda eşleşme yok, boş dizi döndü. Eksik yönetim sonucu reddedildi.'
$HostsEncoding = [NetworkPolicy]::HostsEncoding
function Get-JosqueBlock($Config) { [NetworkPolicy]::Block($Config) }
function Get-JosqueHostsUpdate($Text,$Previous,$Next) { [NetworkPolicy]::UpdateHosts($Text,$Previous,$Next) }
function Set-JosqueHosts($Before,$After) { [NetworkPolicy]::WriteHosts($HostsPath,$BackupDir,$Before,$After) }
function Test-JosqueOverlap($Scope,$Targets) { [NetworkPolicy]::Overlaps($Scope,$Targets) }
$HostsPath = Join-Path $output 'hosts.test'
$BackupDir = $output
$cfg = [Settings]::Parse('{"Discord":true,"Roblox":true,"Hosts":true,"Active":true,"Mode":"auto","Sites":[{"Name":"Site","Enabled":true,"Domains":["www.iana.org","www.example.org"]}]}')
function Assert-True([bool]$Pass,[string]$Reason) { if (-not $Pass) { throw $Reason } }
function Assert-Rejected([scriptblock]$Script,[string]$Text) {
    try { & $Script | Out-Null } catch { if ($_.Exception.Message -like "*$Text*") { return }; throw }
    throw "Beklenen hata gerçekleşmedi. $Text"
}
$sample = "127.0.0.1`tlocalhost`r`n# deneme `n192.0.2.1 other.net www.other.net"
$freshBlock = Get-JosqueBlock ([Settings]::NewInstallation($true,$true))
Assert-True ($freshBlock.Contains("`tdiscord.com") -and $freshBlock -notmatch 'roblox|blox\.com') 'Yeni kurulum hosts kapsamı'
foreach ($enc in @([Text.Encoding]::UTF8,[Text.Encoding]::GetEncoding(1254))) {
    $binary = $enc.GetBytes($sample + ' # İstanbul, şğüç')
    $before = $HostsEncoding.GetString($binary)
    $modified = Get-JosqueHostsUpdate $before $null $cfg
    Assert-True ($modified.StartsWith($before) -and $modified.Contains("`twww.example.org`r`n")) 'Mevcut hosts satırları ya da özel adres değişti.'
    [IO.File]::WriteAllBytes($HostsPath,$binary)
    Set-JosqueHosts $before $modified
    $actual = $HostsEncoding.GetString([IO.File]::ReadAllBytes($HostsPath))
    Assert-True ($actual -ceq $modified) 'hosts yazımı'
    Assert-Rejected { Set-JosqueHosts $before $modified } 'başka bir program'
    Assert-Rejected { Get-JosqueHostsUpdate ($modified -replace 'discord.com','different.org') $cfg $null } 'sonradan'
    $extra = "`r`n192.0.2.99 retained.example.net"
    Assert-True ((Get-JosqueHostsUpdate ($actual+$extra) $cfg $null) -ceq ($before+$extra)) 'Sonradan eklenen satırı koru.'
    Set-JosqueHosts $modified (Get-JosqueHostsUpdate $actual $cfg $null)
    Assert-True ([Convert]::ToBase64String([IO.File]::ReadAllBytes($HostsPath)) -ceq [Convert]::ToBase64String($binary)) 'Bayt düzeyinde geri alma'
}
Assert-Rejected { Get-JosqueHostsUpdate '127.0.0.2 a.net CDN.Discord.com b.net' $null $cfg } 'için kayıt'
Assert-Rejected { Get-JosqueHostsUpdate '# JosqueDPI BEGIN' $null $cfg } 'başka bir'
$cfg.Hosts = $false
Assert-True ((Get-JosqueHostsUpdate $sample $null $cfg) -ceq $sample) 'Onaysız hosts değişikliği'
foreach ($zone in @('.','.com','discord.com','.discord.com','cdn.discord.com','www.iana.org','.iana.org')) {
    Assert-True (Test-JosqueOverlap $zone $cfg.Namespaces()) "Çakışma bulunmadı $zone"
}
foreach ($zone in @('mydiscord.com','.other.net','sub.www.iana.org','example.org')) {
    Assert-True (-not (Test-JosqueOverlap $zone $cfg.Namespaces())) "Hatalı çakışma $zone"
}
Assert-Rejected { & (Join-Path $root 'Manage.ps1') -Action Install } 'kullanım koşullarını'
'PASS  PowerShell söz dizimi, hosts koruması, çakışma ve onay denetimleri'
Add-Type -AssemblyName PresentationFramework
$flags=[Reflection.BindingFlags]'NonPublic,Instance'
$setup=$assembly.GetType('Setup',$true).GetConstructors($flags)[0].Invoke(@($false))
$win=$setup.GetType().GetField('Window',$flags).GetValue($setup)
$ui=@{}
foreach($name in 'Agree','InstallNow','SetupHosts','SetupAuto','SetupAdvanced','TermsText') { $ui[$name]=$win.FindName($name) }
Assert-True ($ui.TermsText.Text.Contains('Sürüm 4.0') -and $ui.TermsText.Text.Contains('WireGuard') -and -not $ui.SetupAdvanced.IsExpanded) 'Yerleşik sözleşme ve sade kurulum'
Assert-True (-not $ui.Agree.IsChecked -and -not $ui.InstallNow.IsEnabled -and -not $ui.SetupHosts.IsChecked) 'Kurulum onayı'
Assert-True ($ui.SetupAuto.IsChecked -and $ui.SetupAuto.Content -match 'Discord' -and $ui.SetupAuto.Content -notmatch 'Roblox') 'İlk kurulum seçeneği'
$ui.Agree.IsChecked = $true
Assert-True ($win.FindName('SetupTray').IsChecked -and $win.FindName('SetupTray').IsEnabled) 'Oturum açılışı seçeneği'
Assert-True $ui.InstallNow.IsEnabled 'Kurulum düğmesi'
$win.Close()
$setup=$assembly.GetType('Setup',$true).GetConstructors($flags)[0].Invoke(@($true))
$win=$setup.GetType().GetField('Window',$flags).GetValue($setup)
Assert-True ($win.FindName('SetupTray').Visibility -eq 'Visible') 'Güncellemede oturum tercihi'
Assert-True ($win.FindName('InstallNow').Content -eq 'Güncelle' -and $win.FindName('SetupAuto').Visibility -eq 'Collapsed' -and
    $win.FindName('SetupAdvanced').Visibility -eq 'Collapsed' -and !$win.FindName('Agree').IsChecked) 'Güncelleme izinleri'
$languageFile = Join-Path $env:LOCALAPPDATA 'JosqueDPI\language.txt'
function Get-CurrentLanguageSetting {
    if ([IO.File]::Exists($languageFile)) { return [IO.File]::ReadAllText($languageFile) }
}
$prior = Get-CurrentLanguageSetting
$win.FindName('Agree').IsChecked=$true
$win.FindName('SetupLanguage').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
$setup=$assembly.GetType('Setup',$true).GetConstructors($flags)[0].Invoke(@($true))
$win=$setup.GetType().GetField('Window',$flags).GetValue($setup)
Assert-True ($win.FindName('InstallNow').Content -eq 'Update' -and !$win.FindName('Agree').IsChecked -and
    !$win.FindName('InstallNow').IsEnabled) 'Dil değişiminde koşullara tekrar onay gerekir'
$win.FindName('CancelSetup').RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
Assert-True ((Get-CurrentLanguageSetting) -ceq $prior) 'Kurulum iptal edilince panelin dil tercihi değişmemeli'
'PASS  WPF ve kurulum ekranı'
