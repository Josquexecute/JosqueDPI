#Requires -Version 5.1
[CmdletBinding()]
param([switch]$Setup)
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName PresentationFramework
$desktop = -not $Setup -and $MyInvocation.InvocationName -ne '.'
if ($desktop) {
    $instanceName = 'Local\JosqueDPI.Show.' + [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $first = $false
    $activate = [Threading.EventWaitHandle]::new($false,'AutoReset',$instanceName,[ref]$first)
    if (-not $first) {
        [void]$activate.Set()
        $activate.Dispose()
        return
    }
    $application = [Windows.Application]::new()
    $application.ShutdownMode = 'OnMainWindowClose'
}
$InstallDir = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'JosqueDPI'
$DataDir = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'JosqueDPI'
$Exe = Join-Path $InstallDir 'JosqueDPI.exe'
$SettingsFile = Join-Path $DataDir 'settings.json'
$AppDir = Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'JosqueDPI'
$AppFile = Join-Path $AppDir 'apps.json'
$Manager = Join-Path $PSScriptRoot 'Manage.ps1'
$Ps = Join-Path $PSHOME 'powershell.exe'
$Utf8 = [Text.UTF8Encoding]::new($false)
$xml = [xml][IO.File]::ReadAllText((Join-Path $PSScriptRoot 'Dashboard.xaml'))
$win = [Windows.Markup.XamlReader]::Load([Xml.XmlNodeReader]::new($xml))
$mark = $win.FindResource('Mark')
$win.Icon = [Windows.Media.DrawingImage]::new($mark.Drawing)
$ui = @{}
foreach ($node in $xml.SelectNodes('//*[@Name]')) { $ui[$node.Name] = $win.FindName($node.Name) }
$area = [Windows.SystemParameters]::WorkArea
$win.MinWidth = [Math]::Min($area.Width,$win.MinWidth)
$win.MinHeight = [Math]::Min($area.Height,$win.MinHeight)
$win.Width = [Math]::Min($area.Width,$win.Width)
$win.Height = [Math]::Min($area.Height,$win.Height)

function Show-Problem([string]$Message) {
    [void][Windows.MessageBox]::Show($win,$Message,'JosqueDPI','OK','Warning')
}

function Invoke-Manager([string]$Options) {
    $arguments = '-NoProfile -STA -File "' + $Manager + '" -Interactive ' + $Options
    if ($arguments.Length -gt 32000) { throw 'Profil listesi çok uzun. Daha az alan adı kullanın.' }
    $win.IsEnabled = $false
    try {
        $process = Start-Process -FilePath $Ps -ArgumentList $arguments -WorkingDirectory ([Environment]::SystemDirectory) -WindowStyle Hidden -Verb RunAs -PassThru
        $process.WaitForExit()
        return $process.ExitCode -eq 0
    } finally { $win.IsEnabled = $true }
}

if ($Setup) {
    $ui.Shell.Visibility = 'Collapsed'
    $ui.SetupView.Visibility = 'Visible'
    $win.Width = [Math]::Min(790,$area.Width)
    $win.Title = 'JosqueDPI kurulumu'
    $ui.SetupPath.Text = "JosqueDPI şu klasöre kurulacak    $InstallDir"
    $ui.TermsText.Text = [IO.File]::ReadAllText((Join-Path $PSScriptRoot 'KULLANIM-KOSULLARI.txt'))
    if (Test-Path -LiteralPath $Exe) {
        $ui.InstallNow.Content = 'Güncelle'
        $ui.SetupAuto.Visibility = $ui.SetupHosts.Visibility = 'Collapsed'
        $ui.SetupPath.Text = "Kurulu profil ve izinler korunacak.   $InstallDir"
    }
    $ui.CancelSetup.Add_Click({ $win.Close() })
    $ui.InstallNow.Add_Click({
        if (-not $ui.Agree.IsChecked) { return }
        try {
            $options = '-Action Install -AcceptTerms'
            if ($ui.SetupHosts.IsChecked) { $options += ' -UseHosts' }
            if (-not $ui.SetupAuto.IsChecked) { $options += ' -StartPaused' }
            $win.Cursor = 'Wait'
            if (Test-Path -LiteralPath (Join-Path $PSScriptRoot 'Build.ps1')) {
                & (Join-Path $PSScriptRoot 'Build.ps1')
            }
            if (Invoke-Manager $options) {
                Start-Process -FilePath $Exe
                $win.Close()
            }
        } catch { Show-Problem $_.Exception.Message }
        finally { $win.Cursor = 'Arrow' }
    })
    if ($MyInvocation.InvocationName -ne '.') { [void]$win.ShowDialog() }
    return
}

[void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes($Exe))
$ui.Version.Text = 'Sürüm ' + [JosqueProxy]::Version
$ui.Method.ItemsSource = [string[]](@('Otomatik') + [JosqueProxy]::Strategies)
$script:Loading = $true
$script:Dirty = $false
$script:Config = $null
$script:Sites = [Collections.Generic.List[SiteProfile]]::new()
$script:Apps = [Collections.Generic.List[object]]::new()
$script:Checks = @()
$script:Report = @()
$script:StateKey = ''

function Set-Feedback([string]$Text) { $ui.Feedback.Text = $Text }

function Set-Dirty {
    if ($script:Loading) { return }
    $script:Dirty = $true
    $ui.Apply.Visibility = 'Visible'
    Set-Feedback 'Değişiklikler henüz uygulanmadı.'
}

function Update-State {
    $service = Get-Service -Name JosqueDPI -ErrorAction SilentlyContinue
    $active = $script:Config.Active
    $running = $service -and $service.Status -eq 'Running'
    $state = if ($active -and $running) { 'Yönlendirme açık' } elseif ($active) { 'Hizmet durmuş' } else { 'Yönlendirme kapalı' }
    $ui.TitleState.Text = $state
    $ui.SideStatus.Text = $state
    $ui.CurrentStart.Text = if ($service.StartType -eq 'Automatic') { 'Otomatik' } else { 'Kapalı' }
    $ui.CurrentDns.Text = if ($running -and $active) { 'HTTPS üzerinden' } else { 'Sistem ayarı' }
    $method = $script:Config.Mode
    if ($method -eq 'auto') {
        $method = 'Otomatik'
        $learned = Join-Path $DataDir 'Engine\strategy.txt'
        if (Test-Path -LiteralPath $learned) {
            $name = [IO.File]::ReadAllText($learned).Trim() -replace '^v\d+:',''
            if ($name -in [JosqueProxy]::Strategies) { $method += " · $name" }
        }
    }
    $ui.CurrentMode.Text = $method
    $ui.Power.Content = if ($active) { 'Durdur' } else { 'Başlat' }
    if ($active -and $running) {
        $ui.StateDot.Fill = '#225448'
        $ui.StateIcon.Stroke = $ui.SideStatus.Foreground = '#6CEAC3'
        $ui.StateIcon.Data = 'M2,11 L8,17 23,2'
        $ui.DetailState.Text = 'X düğmesi paneli bildirim alanına küçültür.'
    } else {
        $ui.StateDot.Fill = '#493820'
        $ui.StateIcon.Stroke = $ui.SideStatus.Foreground = '#FFD185'
        $ui.StateIcon.Data = 'M5,2 V20 M19,2 V20'
        $ui.DetailState.Text = if ($active) { 'Ayarlar bölümünden onarın veya yönlendirmeyi durdurun.' } else { 'Bilgisayar genelinde JosqueDPI yönlendirmesi kapalı.' }
    }
    $enabledSites = @($script:Sites | Where-Object Enabled).Count
    $ui.SiteCount.Text = if ($enabledSites) { "$enabledSites etkin özel profil" } else { 'Ek alan adı yönlendirmesi yok' }
}

function Reset-SiteForm {
    $ui.SiteList.SelectedIndex = -1
    $ui.SiteName.Clear()
    $ui.Domains.Clear()
    $ui.SiteEnabled.IsChecked = $true
    $ui.SaveSite.Content = 'Listeye ekle'
    $ui.RemoveSite.IsEnabled = $false
}

function Update-Sites {
    $ui.SiteList.Items.Clear()
    foreach ($item in $script:Sites) {
        $state = if ($item.Enabled) { 'Açık' } else { 'Kapalı' }
        [void]$ui.SiteList.Items.Add("$($item.Name)   ·   $state   ·   $($item.Domains.Length) adres")
    }
    $ui.SiteHint.Text = if ($script:Sites.Count) { 'Düzenlemek için profil seçin.' } else { 'Henüz özel profil yok.' }
    Reset-SiteForm
    Update-State
}

function Read-Configuration {
    $script:Loading = $true
    try {
        $script:StateKey = (Get-FileHash -LiteralPath $SettingsFile).Hash
        $script:Config = [Settings]::Parse([IO.File]::ReadAllText($SettingsFile))
        $ui.Discord.IsChecked = $script:Config.Discord
        $ui.Roblox.IsChecked = $script:Config.Roblox
        $ui.UseHosts.IsChecked = $script:Config.Hosts
        $ui.Method.SelectedItem = if ($script:Config.Mode -eq 'auto') { 'Otomatik' } else { $script:Config.Mode }
        $script:Sites.Clear()
        foreach ($site in $script:Config.Sites) { $script:Sites.Add($site) }
        Update-Sites
        $script:Dirty = $false
        $ui.Apply.Visibility = 'Collapsed'
        $checkTimer.Stop()
        $ui.TestRows.Children.Clear()
        $ui.Check.IsEnabled = $true
        $ui.SaveReport.IsEnabled = $false
        $ui.Result.Text = 'Henüz ölçüm yok'
    } finally { $script:Loading = $false }
}

function Save-Configuration([bool]$Active) {
    try {
        $next = [Settings]::new()
        $next.Discord = $ui.Discord.IsChecked
        $next.Roblox = $ui.Roblox.IsChecked
        $next.Hosts = $ui.UseHosts.IsChecked
        $next.Mode = if ($ui.Method.SelectedIndex -eq 0) { 'auto' } else { $ui.Method.SelectedItem }
        $next.Active = $Active
        $next.Sites = $script:Sites.ToArray()
        if ($Active -and $script:Config.Active -and -not $next.Namespaces().Length) { $next.Active = $false }
        $json = [Settings]::Parse($next.ToJson()).ToJson()
        $options = '-Action Apply -Expected ' + $script:StateKey + ' -Configuration ' + [Convert]::ToBase64String($Utf8.GetBytes($json))
        if ($next.Hosts -and -not $script:Config.Hosts) {
            if ([Windows.MessageBox]::Show($win,'Etkinleştirme sırasında hosts yedeklensin ve seçili adresler eklensin mi?','hosts izni','YesNo','Question','No') -ne 'Yes') { return }
            $options += ' -UseHosts'
        }
        if (Invoke-Manager $options) {
            Read-Configuration
            if ($next.Active) { Set-Feedback 'Ayarlar uygulandı. Açık uygulamaları yeniden başlatmanız gerekebilir.' }
            else { Set-Feedback 'Ayarlar kaydedildi. Bilgisayar geneli yönlendirme kapalı.' }
        }
    } catch { Show-Problem $_.Exception.GetBaseException().Message }
}

$ui.Apply.Add_Click({ Save-Configuration $script:Config.Active })
$ui.Power.Add_Click({ Save-Configuration (-not $script:Config.Active) })
$ui.Discord.Add_Click({ Set-Dirty })
$ui.Roblox.Add_Click({ Set-Dirty })
$ui.UseHosts.Add_Click({ Set-Dirty })
$ui.Method.Add_SelectionChanged({ Set-Dirty })
$ui.SiteList.Add_SelectionChanged({
    $index = $ui.SiteList.SelectedIndex
    if ($index -lt 0) { return }
    $site = $script:Sites[$index]
    $ui.SiteName.Text = $site.Name
    $ui.Domains.Text = $site.Domains -join "`r`n"
    $ui.SiteEnabled.IsChecked = $site.Enabled
    $ui.SaveSite.Content = 'Profili güncelle'
    $ui.RemoveSite.IsEnabled = $true
})
$ui.NewSite.Add_Click({ Reset-SiteForm; [void]$ui.SiteName.Focus() })
$ui.RemoveSite.Add_Click({
    $i = $ui.SiteList.SelectedIndex
    if ($i -ge 0) { $script:Sites.RemoveAt($i); Update-Sites; Set-Dirty }
})
$ui.SaveSite.Add_Click({
    try {
        $site = [SiteProfile]::new()
        $site.Name = $ui.SiteName.Text.Trim()
        $site.Enabled = $ui.SiteEnabled.IsChecked
        $site.Domains = [string[]]@($ui.Domains.Text -split '[,;\s]+' | Where-Object { $_ } | ForEach-Object { [JosqueRoutes]::Normalize($_) } | Sort-Object -Unique)
        $all = [Collections.Generic.List[SiteProfile]]::new($script:Sites)
        if ($ui.SiteList.SelectedIndex -ge 0) { $all[$ui.SiteList.SelectedIndex] = $site } else { $all.Add($site) }
        $check = [Settings]::new()
        $check.Mode = 'auto'
        $check.Discord = $ui.Discord.IsChecked
        $check.Roblox = $ui.Roblox.IsChecked
        $check.Sites = $all.ToArray()
        [void][Settings]::Parse($check.ToJson())
        $script:Sites = $all
        Update-Sites
        Set-Dirty
    } catch { Show-Problem $_.Exception.GetBaseException().Message }
})

function Update-Processes {
    $ui.Processes.ItemsSource = @(Get-Process | Where-Object { $_.SessionId -eq [Diagnostics.Process]::GetCurrentProcess().SessionId } |
        Sort-Object ProcessName,Id | ForEach-Object {
            [pscustomobject]@{ Id=$_.Id; Label="$($_.ProcessName)  ·  $($_.Id)"; Name=$_.ProcessName }
        })
    $ui.Suggestions.Items.Clear()
}

$ui.Scan.Add_Click({ Update-Processes })
$ui.Processes.Add_SelectionChanged({ $ui.Suggestions.Items.Clear() })
$ui.Suggest.Add_Click({
    try {
        $selected = $ui.Processes.SelectedItem
        if (-not $selected) { Set-Feedback 'Önce çalışan bir uygulama seçin.'; return }
        $ui.Suggestions.Items.Clear()
        $current = Get-Process -Id $selected.Id -ErrorAction Stop
        if ($current.ProcessName -ne $selected.Name) { throw 'İşlem değişti. Listeyi yenileyin.' }
        $connections = @(Get-NetTCPConnection -State Established -OwningProcess $selected.Id -RemotePort 443 -ErrorAction SilentlyContinue |
            Where-Object { -not [Net.IPAddress]::IsLoopback([ipaddress]$_.RemoteAddress) } | ForEach-Object RemoteAddress)
        $records = @(Get-DnsClientCache)
        $resolved = @{}
        foreach ($record in $records) {
            if ($record.Type -in 1,28 -and $record.Data -in $connections) {
                $resolved[$record.Entry.TrimEnd('.')] = $true
            }
        }
        $aliases = @($records | Where-Object Type -eq 5)
        do {
            $previousCount = $resolved.Count
            foreach ($alias in $aliases) {
                if ($resolved.ContainsKey($alias.Data.TrimEnd('.'))) { $resolved[$alias.Entry.TrimEnd('.')] = $true }
            }
        } while ($previousCount -lt $resolved.Count)
        $names = @($resolved.Keys | ForEach-Object {
            try { [JosqueRoutes]::Normalize($_) } catch { }
        } | Sort-Object Length)
        foreach ($name in $names) { [void]$ui.Suggestions.Items.Add($name) }
        if ($names.Count) { Set-Feedback "$($names.Count) olası adres bulundu. Yalnızca tanıdıklarınızı ekleyin." }
        else { Set-Feedback 'Eşleşme yok. Uygulamada bir sayfa açın, gerekirse başka bir alt işlem seçin.' }
    } catch { Show-Problem $_.Exception.Message }
})
$ui.AddSuggestion.Add_Click({
    if (-not $ui.Suggestions.SelectedItems.Count) { Set-Feedback 'Önce önerilerden seçim yapın.'; return }
    if (-not $ui.SiteName.Text) { $ui.SiteName.Text = $ui.Processes.SelectedItem.Name }
    $ui.Domains.Text = ((@($ui.Domains.Text.Trim()) + @($ui.Suggestions.SelectedItems)) -join "`r`n").Trim()
    $ui.PageScroll.ScrollToTop()
    [void]$ui.Domains.Focus()
    Set-Feedback 'Adresi kontrol edip profili listeye ekleyin.'
})

function Update-AppSelection {
    $item = $ui.AppList.SelectedItem
    $ui.Launch.IsEnabled = $ui.ForgetApp.IsEnabled = $ui.Chromium.IsEnabled = [bool]$item
    $ui.Chromium.IsChecked = [bool]$item.Chromium
    $ui.ExePath.Text = [string]$item.Path
    $ui.EmptyApps.Visibility = if ($script:Apps.Count) { 'Collapsed' } else { 'Visible' }
}

function Save-Apps {
    [void][IO.Directory]::CreateDirectory($AppDir)
    $json = ConvertTo-Json -InputObject $script:Apps.ToArray() -Depth 4
    $file = Join-Path $AppDir ([guid]::NewGuid().ToString('N') + '.tmp')
    [IO.File]::WriteAllText($file,$json,$Utf8)
    if ([IO.File]::Exists($AppFile)) { [IO.File]::Replace($file,$AppFile,(Join-Path $AppDir 'apps.previous.json')) }
    else { [IO.File]::Move($file,$AppFile) }
    $ui.AppList.Items.Refresh()
    Update-AppSelection
}

$ui.AppList.Add_SelectionChanged({ Update-AppSelection })
$ui.AddApp.Add_Click({
    try {
        $picker = [Microsoft.Win32.OpenFileDialog]::new()
        $picker.Filter = 'Windows uygulaması (*.exe)|*.exe'
        $picker.Title = 'Güvendiğiniz uygulamayı seçin'
        if (-not $picker.ShowDialog($win)) { return }
        $path = [AppProxy]::CheckPath($picker.FileName)
        if ($path -eq $Exe) { throw 'JosqueDPI yerine başka bir uygulama seçin.' }
        if ($path -in @($script:Apps | ForEach-Object Path)) { throw 'Bu dosya zaten listede.' }
        $name = [IO.Path]::GetFileName($path)
        $script:Apps.Add([pscustomobject]@{ Name=$name; Path=$path; Chromium=($name -match '^(chrome|msedge|brave|vivaldi|opera|discord|code)\.exe$') })
        Save-Apps
        $ui.AppList.SelectedIndex = $script:Apps.Count - 1
        Set-Feedback 'Uygulama eklendi. Hazır olduğunuzda Başlat düğmesini kullanın.'
    } catch { Show-Problem $_.Exception.GetBaseException().Message }
})
$ui.Chromium.Add_Click({
    try {
        $ui.AppList.SelectedItem.Chromium = $ui.Chromium.IsChecked
        Save-Apps
    } catch { Show-Problem $_.Exception.Message }
})
$ui.ForgetApp.Add_Click({
    try {
        if ($ui.AppList.SelectedIndex -lt 0) { return }
        $script:Apps.RemoveAt($ui.AppList.SelectedIndex)
        $ui.AppList.SelectedIndex = -1
        Save-Apps
        Set-Feedback 'Listeden çıkarıldı. Uygulama dosyası korundu.'
    } catch { Show-Problem $_.Exception.Message }
})
$ui.Launch.Add_Click({
    try {
        $item = $ui.AppList.SelectedItem
        $path = [AppProxy]::CheckPath($item.Path)
        $option = if ($item.Chromium) { '--chromium' } else { '--app' }
        Start-Process -FilePath $Exe -ArgumentList ($option + ' "' + $path + '"') -WorkingDirectory $InstallDir
        Set-Feedback 'Başlatma isteği gönderildi. Kullanılan proxy desteği uygulamaya bağlıdır.'
    } catch { Show-Problem $_.Exception.GetBaseException().Message }
})

function Update-Log {
    $file = Join-Path $DataDir 'Engine\service.log'
    $lines = if (Test-Path -LiteralPath $file) {
        Get-Content -LiteralPath $file -Encoding UTF8 -Tail 120 | Where-Object { -not $ui.OnlyErrors.IsChecked -or $_.Contains('[!]') }
    }
    $ui.LogText.Text = if ($lines) { $lines -join "`r`n" } else { 'Gösterilecek olay yok.' }
    $ui.LogText.ScrollToEnd()
}

function Show-Page([string]$Name) {
    foreach ($page in $ui.Pages.Children) { $page.Visibility = if ($page.Name -eq $Name) { 'Visible' } else { 'Collapsed' } }
    $ui.PageScroll.ScrollToTop()
    if (-not $script:Dirty) {
        $tips = @{
            Home='Uygulamaları ayrı başlatmak için Uygulamalar bölümünü kullanın.'
            Apps='Listeden çıkarma işlemi diskteki dosyayı korur.'
            Sites='Yeni profil oluşturun veya çalışan bir uygulamanın kullandığı adresleri bulun.'
            Test='Yalnızca etkin profiller kontrol edilir.'
            Log='Günlükler bu bilgisayarda tutulur.'
            Settings='Sistem ayarlarını uygulamak için yönetici izni gerekir.'
        }
        Set-Feedback $tips[$Name]
    }
    if ($Name -eq 'Log') { Update-Log }
    if ($Name -eq 'Sites' -and -not $ui.Processes.Items.Count) { Update-Processes }
    if ($Name -eq 'Home') { Update-State }
}

foreach ($tab in $ui.Nav.Children) { $tab.Add_Checked({ Show-Page ($this.Name -replace 'Tab$','') }) }
$ui.GoSites.Add_Click({ $ui.SitesTab.IsChecked = $true })
$ui.GoApps.Add_Click({ $ui.AppsTab.IsChecked = $true })
$ui.GoTest.Add_Click({ $ui.TestTab.IsChecked = $true; Start-Checks })
$ui.Check.Add_Click({ Start-Checks })
$ui.RefreshLog.Add_Click({ Update-Log })
$ui.OnlyErrors.Add_Click({ Update-Log })
$ui.Repair.Add_Click({
    try {
        if (Invoke-Manager '-Action Repair') { Read-Configuration; Set-Feedback 'Kayıtlı yönlendirme ayarları yeniden uygulandı.' }
    } catch { Show-Problem $_.Exception.Message }
})
$ui.Remove.Add_Click({
    try {
        if (Invoke-Manager '-Action Uninstall -ConfirmRemoval') {
            if (-not (Test-Path -LiteralPath $Exe)) { $script:ExitPanel = $true; $win.Close() }
        }
    } catch { Show-Problem $_.Exception.Message }
})
foreach ($btn in @($ui.License,$ui.Terms)) {
    $btn.Add_Click({
        $filename = if ($this.Name -eq 'License') { 'LICENSE' } else { 'KULLANIM-KOSULLARI.txt' }
        Start-Process -FilePath (Join-Path ([Environment]::SystemDirectory) 'notepad.exe') -ArgumentList ('"' + (Join-Path $PSScriptRoot $filename) + '"')
    })
}

function Start-Checks {
    if (-not $ui.Check.IsEnabled) { return }
    if (-not $script:Config.Active) { Set-Feedback 'Test için önce Bağlantı ekranında yönlendirmeyi başlatın.'; return }
    if ($script:Dirty) { Set-Feedback 'Önce bekleyen değişiklikleri uygulayın.'; return }
    $ui.Check.IsEnabled = $ui.SaveReport.IsEnabled = $false
    $ui.TestRows.Children.Clear()
    $script:Report = @()
    $script:Checks = @(foreach ($address in $script:Config.CheckHosts()) {
        $panel = [Windows.Controls.DockPanel]::new()
        $panel.Margin = '0,9,0,9'
        $right = [Windows.Controls.TextBlock]::new()
        $right.Text = 'Sınanıyor…'
        $right.Margin = '10,0,0,0'
        $right.Foreground = '#B0BCCD'
        [Windows.Controls.DockPanel]::SetDock($right,'Right')
        [void]$panel.Children.Add($right)
        $left = [Windows.Controls.TextBlock]::new()
        $left.Text = $address
        $left.TextWrapping = 'Wrap'
        [void]$panel.Children.Add($left)
        [void]$ui.TestRows.Children.Add($panel)
        [pscustomobject]@{Target=$address; Label=$right; Task=[ConnectionCheck]::Run($address); Shown=$false}
    })
    $ui.Result.Text = 'Bağlantılar kontrol ediliyor…'
    $checkTimer.Start()
}

function Update-Checks {
    $done = $true
    foreach ($check in $script:Checks) {
        if ($check.Shown) { continue }
        if (-not $check.Task.IsCompleted) { $done = $false; continue }
        $check.Shown = $true
        $result = $check.Task.Result
        $label = if ($result.Http) { "TLS doğrulandı   ·   HTTP $($result.Http)   ·   $($result.Milliseconds) ms" } else { $result.Error }
        $check.Label.Text = $label
        $check.Label.Foreground = if ($result.Http) { '#6CEAC3' } else { '#FFBE91' }
        $script:Report += "$($check.Target)  $label"
    }
    if ($done) {
        $checkTimer.Stop()
        $count = @($script:Checks | Where-Object { $_.Task.Result.Http -gt 0 }).Count
        $ui.Result.Text = "$count / $($script:Checks.Count) adresin TLS bağlantısı doğrulandı"
        $ui.Check.IsEnabled = $ui.SaveReport.IsEnabled = $true
        Set-Feedback 'Test tamamlandı. Raporda yalnızca hedefler, süreler ve sonuçlar bulunur.'
    }
}

$ui.SaveReport.Add_Click({
    try {
        $dialog = [Microsoft.Win32.SaveFileDialog]::new()
        $dialog.Filter = 'Metin dosyası|*.txt'
        $dialog.FileName = 'JosqueDPI-test.txt'
        if ($dialog.ShowDialog($win)) { [IO.File]::WriteAllLines($dialog.FileName,[string[]]$script:Report,$Utf8) }
    } catch { Show-Problem $_.Exception.Message }
})
$checkTimer = [Windows.Threading.DispatcherTimer]::new()
$checkTimer.Interval = [timespan]::FromMilliseconds(300)
$checkTimer.Add_Tick({ Update-Checks })
$win.Add_Activated({ if ($script:Config) { Update-State } })
$script:ExitPanel = $false
$script:Tray = $null

function Show-JosquePanel {
    if (-not $win.IsEnabled) { return }
    if (-not (Test-Path -LiteralPath $Exe)) { $script:ExitPanel = $true; $win.Close(); return }
    if (-not $win.IsVisible) { $win.Show() }
    if ($win.WindowState -eq 'Minimized') { $win.WindowState = 'Normal' }
    [void]$win.Activate()
}

function Start-JosqueTray {
    Add-Type -AssemblyName System.Windows.Forms,System.Drawing
    $script:Tray = [Windows.Forms.NotifyIcon]::new()
    $script:Tray.Icon = [Drawing.Icon]::ExtractAssociatedIcon($Exe)
    $script:Tray.Text = 'JosqueDPI'
    $script:Tray.ContextMenuStrip = [Windows.Forms.ContextMenuStrip]::new()
    $open = $script:Tray.ContextMenuStrip.Items.Add("JosqueDPI'yi aç")
    $quit = $script:Tray.ContextMenuStrip.Items.Add('Panelden çık')
    $quit.ToolTipText = 'Ağ hizmeti çalışmaya devam eder.'
    $open.Add_Click({ Show-JosquePanel })
    $script:Tray.Add_MouseClick({ param($sender,$click) if ($click.Button -eq 'Left') { Show-JosquePanel } })
    $quit.Add_Click({
        if ($script:Dirty) { Show-JosquePanel }
        $script:ExitPanel = $true
        $win.Close()
    })
    $script:Tray.Visible = $true
}

function Stop-JosqueTray {
    if (-not $script:Tray) { return }
    $script:Tray.Visible = $false
    if ($script:Tray.ContextMenuStrip) { $script:Tray.ContextMenuStrip.Dispose() }
    if ($script:Tray.Icon) { $script:Tray.Icon.Dispose() }
    $script:Tray.Dispose()
    $script:Tray = $null
}

$win.Add_Closed({ $checkTimer.Stop() })
$win.Add_Closing({
    param($sender,$closing)
    if ($script:Tray -and $script:Tray.Visible -and -not $script:ExitPanel) {
        $closing.Cancel = $true
        $win.Hide()
        return
    }
    if ($script:Dirty -and (Test-Path -LiteralPath $Exe)) {
        $closing.Cancel = [Windows.MessageBox]::Show($win,'Uygulanmamış değişiklikler silinsin mi?','JosqueDPI','YesNo','Question','No') -ne 'Yes'
        if ($closing.Cancel) { $script:ExitPanel = $false }
    }
})

try {
    Read-Configuration
    if ([IO.File]::Exists($AppFile)) {
        try {
            foreach ($entry in ([IO.File]::ReadAllText($AppFile) | ConvertFrom-Json)) {
                if ([string]::IsNullOrWhiteSpace($entry.Path)) { throw 'Eksik yol' }
                $script:Apps.Add([pscustomobject]@{Name=[IO.Path]::GetFileName($entry.Path);Path=[string]$entry.Path;Chromium=[bool]$entry.Chromium})
            }
        } catch {
            $script:Apps.Clear()
            $ui.AddApp.IsEnabled = $false
            $ui.EmptyApps.Text = "Uygulama listesi okunamadı. Ayarlar korundu. $AppFile"
        }
    }
    $ui.AppList.ItemsSource = $script:Apps
    Update-AppSelection
    Set-Feedback 'Uygulamaları ayrı başlatmak için Uygulamalar bölümünü kullanın.'
    if ($desktop) {
        Start-JosqueTray
        $restoreTimer = [Windows.Threading.DispatcherTimer]::new()
        $restoreTimer.Interval = [timespan]::FromMilliseconds(500)
        $restoreTimer.Add_Tick({ if ($activate.WaitOne(0)) { Show-JosquePanel } })
        $restoreTimer.Start()
        [void]$application.Run($win)
    }
} catch {
    if ($MyInvocation.InvocationName -eq '.') { throw }
    Show-Problem $_.Exception.GetBaseException().Message
    exit 1
} finally {
    if ($desktop) {
        if ($restoreTimer) { $restoreTimer.Stop() }
        Stop-JosqueTray
        $activate.Dispose()
    }
}
