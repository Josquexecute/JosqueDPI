#Requires -Version 5.1
[CmdletBinding()]
param([switch]$Setup, [int]$LookupProcess, [guid]$LookupKey)
$ErrorActionPreference = 'Stop'
$InstallDir = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'JosqueDPI'
$Exe = Join-Path $InstallDir 'JosqueDPI.exe'

function Find-AppSites([string]$Path, [bool]$WithPermission = $false) {
    $ErrorActionPreference = 'Stop'
    $session = [Diagnostics.Process]::GetCurrentProcess().SessionId
    $ids = @(Get-Process | Where-Object { $_.SessionId -eq $session -and $_.Path -eq $Path } | ForEach-Object Id)
    if (-not $ids.Count) { return }
    if ($WithPermission) {
        # Yükseltilmiş işlem yalnızca bu oturumdaki eşleşmeleri belleğe yazar.
        $key = [guid]::NewGuid()
        $buffer = [IO.MemoryMappedFiles.MemoryMappedFile]::CreateNew("Local\JosqueDPI.Lookup.$key",65536)
        try {
            $panel = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'JosqueDPI\JosqueDPI.ps1'
            $arguments = '-NoProfile -File "' + $panel + '" -LookupProcess ' + [int]$ids[0] + ' -LookupKey ' + $key
            $worker = Start-Process -FilePath (Join-Path $PSHOME 'powershell.exe') -ArgumentList $arguments -Verb RunAs -PassThru -WindowStyle Hidden -WorkingDirectory ([Environment]::SystemDirectory)
            try {
                if (-not $worker.WaitForExit(20000) -or $worker.ExitCode -ne 0) { throw 'Adresler okunamadı.' }
            } finally { $worker.Dispose() }
            $reader = [IO.BinaryReader]::new($buffer.CreateViewStream())
            try {
                $value = $reader.ReadString()
                if ($value) { $value.Split("`n") | ForEach-Object { [JosqueRoutes]::Normalize($_) } }
            } finally { $reader.Dispose() }
        } finally { $buffer.Dispose() }
        return
    }
    $connections = @(Get-NetTCPConnection -State Established -OwningProcess $ids -RemotePort 443 -ErrorAction SilentlyContinue |
        Where-Object { -not [Net.IPAddress]::IsLoopback([ipaddress]$_.RemoteAddress) } | ForEach-Object RemoteAddress)
    if (-not $connections.Count) { return }
    $records = @(Get-DnsClientCache)
    if (-not $records.Count -and -not [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
        throw [UnauthorizedAccessException]::new('DNS önbelleği okunamadı.')
    }
    $resolved = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($record in $records) {
        if ($record.Data -in $connections) { [void]$resolved.Add($record.Name); [void]$resolved.Add($record.Entry) }
    }
    do {
        $previousCount = $resolved.Count
        foreach ($record in $records) {
            if ($record.Type -eq 5 -and $resolved.Contains($record.Data)) {
                [void]$resolved.Add($record.Name)
                [void]$resolved.Add($record.Entry)
            }
        }
    } while ($previousCount -lt $resolved.Count)
    $resolved | ForEach-Object {
        try { [JosqueRoutes]::Normalize($_) } catch { }
    } | Sort-Object -Unique
}

if ($PSBoundParameters.ContainsKey('LookupProcess') -or $PSBoundParameters.ContainsKey('LookupKey')) {
    if ($LookupProcess -le 0 -or $LookupKey -eq [guid]::Empty) { throw 'Geçersiz arama.' }
    $target = Get-Process -Id $LookupProcess
    if (-not $target.Path -or $target.SessionId -ne [Diagnostics.Process]::GetCurrentProcess().SessionId) { throw 'Uygulama bulunamadı.' }
    [void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes($Exe))
    $result = (Find-AppSites $target.Path) -join "`n"
    $buffer = [IO.MemoryMappedFiles.MemoryMappedFile]::OpenExisting("Local\JosqueDPI.Lookup.$LookupKey",'Write')
    try {
        $writer = [IO.BinaryWriter]::new($buffer.CreateViewStream(0,65536,'Write'))
        try { $writer.Write([string]$result) } finally { $writer.Dispose() }
    } finally { $buffer.Dispose() }
    return
}

Add-Type -AssemblyName PresentationFramework
Add-Type -AssemblyName System.Drawing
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
$DataDir = Join-Path ([Environment]::GetFolderPath('CommonApplicationData')) 'JosqueDPI'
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

$panelEngine = Join-Path $PSScriptRoot 'bin\JosqueDPI.exe'
if ($PSScriptRoot -eq $InstallDir -or -not (Test-Path -LiteralPath $panelEngine)) { $panelEngine = $Exe }
[void][Reflection.Assembly]::Load([IO.File]::ReadAllBytes($panelEngine))
$ui.Version.Text = 'Sürüm ' + [JosqueProxy]::Version
$ui.Method.ItemsSource = [string[]](@('Otomatik') + [JosqueProxy]::Strategies)
$script:Loading = $true
$script:Dirty = $false
$script:Config = $null
$script:Editing = $null
$script:AppPath = $null
$script:Finder = $null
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
}

function Read-Configuration {
    $script:Loading = $true
    try {
        $script:StateKey = (Get-FileHash -LiteralPath $SettingsFile).Hash
        $settingsText = [IO.File]::ReadAllText($SettingsFile)
        $script:Config = [Settings]::Parse($settingsText)
        $ui.Discord.IsChecked = $script:Config.Discord
        $ui.RobloxRow.Visibility = if ($null -eq $script:Config.Roblox) { 'Collapsed' } else { 'Visible' }
        $ui.Roblox.IsChecked = [bool]$script:Config.Roblox
        $ui.UseHosts.IsChecked = $script:Config.Hosts
        $ui.Method.SelectedItem = if ($script:Config.Mode -eq 'auto') { 'Otomatik' } else { $script:Config.Mode }
        # Anahtarlar, kullanıcı Uygula'ya basana kadar kayıtlı ayarları değiştirmemeli.
        $ui.SiteRows.ItemsSource = [Settings]::Parse($settingsText).Sites
        Update-State
        $script:Dirty = $false
        $ui.Apply.Visibility = 'Collapsed'
        $checkTimer.Stop()
        $ui.TestRows.Children.Clear()
        $ui.Check.IsEnabled = $true
        $ui.SaveReport.IsEnabled = $false
        $ui.Result.Text = 'Henüz ölçüm yok'
    } finally { $script:Loading = $false }
}

function Save-Configuration([bool]$Active, [SiteProfile[]]$Profiles = $ui.SiteRows.ItemsSource) {
    $next = [Settings]::new()
    $next.Discord = $ui.Discord.IsChecked
    if ($null -ne $script:Config.Roblox) { $next.Roblox = $ui.Roblox.IsChecked }
    $next.Hosts = $ui.UseHosts.IsChecked
    $next.Mode = if ($ui.Method.SelectedIndex -eq 0) { 'auto' } else { $ui.Method.SelectedItem }
    $next.Active = $Active
    $next.Sites = $Profiles
    if ($Active -and $script:Config.Active -and -not $next.Namespaces().Length) { $next.Active = $false }
    $json = [Settings]::Parse($next.ToJson()).ToJson()
    $options = '-Action Apply -Expected ' + $script:StateKey + ' -Configuration ' + [Convert]::ToBase64String($Utf8.GetBytes($json))
    if ($next.Hosts -and -not $script:Config.Hosts) {
        if ([Windows.MessageBox]::Show($win,'Etkinleştirme sırasında hosts yedeklensin ve seçili adresler eklensin mi?','hosts izni','YesNo','Question','No') -ne 'Yes') { return $false }
        $options += ' -UseHosts'
    }
    if (-not (Invoke-Manager $options)) { return $false }
    Read-Configuration
    if ($next.Active) { Set-Feedback 'Ayarlar uygulandı. Açık uygulamaları yeniden başlatmanız gerekebilir.' }
    else { Set-Feedback 'Ayarlar kaydedildi. Bilgisayar geneli yönlendirme kapalı.' }
    return $true
}

foreach ($btn in @($ui.Apply,$ui.Power)) {
    $btn.Add_Click({
        try {
            $active = $script:Config.Active
            if ($this -eq $ui.Power) { $active = -not $active }
            [void](Save-Configuration $active)
        }
        catch { Show-Problem $_.Exception.GetBaseException().Message }
    })
}
$ui.Discord.Add_Click({ Set-Dirty })
$ui.Roblox.Add_Click({ Set-Dirty })
$ui.UseHosts.Add_Click({ Set-Dirty })
$ui.Method.Add_SelectionChanged({ Set-Dirty })

function ConvertTo-SiteAddress([string]$Text) {
    foreach ($token in $Text.Trim() -split '\s+') {
        if (-not $token) { continue }
        if ($token -match '[/#?:@\\]') {
            $link = if ($token -match '^https?://') { $token } else { 'https://' + $token }
            $uri = $null
            if ($token.Contains('\') -or -not [uri]::TryCreate($link,'Absolute',[ref]$uri) -or $uri.UserInfo -or $uri.HostNameType -ne 'Dns') {
                throw 'Bir site adresi veya geçerli bir web bağlantısı girin.'
            }
            [JosqueRoutes]::Normalize($uri.Host)
        } else {
            foreach ($address in $token -split '[,;]') {
                if ($address) { [JosqueRoutes]::Normalize($address) }
            }
        }
    }
}

function Get-CheckedAddresses {
    foreach ($box in $ui.Suggestions.Children) {
        if ($box.IsChecked) { [string]$box.Content }
    }
}

function Test-EditorChanged {
    if ($ui.Editor.Visibility -ne 'Visible') { return $false }
    return $ui.SiteName.Text -cne $script:InitialName -or $ui.Domains.Text -cne $script:InitialDomains -or [bool](Get-CheckedAddresses)
}

function Reset-SiteForm {
    Stop-Discovery
    $script:Editing = $script:AppPath = $null
    $ui.Suggestions.Children.Clear()
    $ui.SuggestionScroll.ScrollToTop()
    $ui.AppSearch.Clear()
    $ui.SiteName.Clear()
    $ui.Domains.Clear()
    $ui.Editor.Visibility = $ui.SaveSite.Visibility = $ui.RemoveSite.Visibility = $ui.InputError.Visibility = 'Collapsed'
    $ui.Picker.Visibility = $ui.SwapEntry.Visibility = 'Visible'
    $ui.EditorTitle.Text = 'Uygulama ekle'
    $ui.SwapEntry.Content = 'Site ekle'
}

function Open-SiteEditor([SiteProfile]$Site, [string]$Path, [switch]$Picker) {
    if ((Test-EditorChanged) -and [Windows.MessageBox]::Show($win,'Kaydetmediğiniz değişiklikler silinsin mi?','JosqueDPI','YesNo','Question','No') -ne 'Yes') {
        $ui.SitesTab.IsChecked = $true
        return
    }
    Reset-SiteForm
    if ($Picker) {
        if ($ui.SitesTab.IsChecked) { Update-Processes }
        $ui.SitesTab.IsChecked = $true
        [void]$ui.AppSearch.Focus()
        return
    }
    $script:Editing = $Site
    $script:AppPath = $Path
    $ui.Picker.Visibility = 'Collapsed'
    $ui.Editor.Visibility = $ui.SaveSite.Visibility = 'Visible'
    $ui.Discovery.Visibility = if ($Path) { 'Visible' } else { 'Collapsed' }
    $ui.SwapEntry.Content = 'Uygulama seç'
    $ui.SaveSite.Content = 'Ekle'
    $ui.AddressLabel.Text = 'Site adresi'
    $ui.EditorHelp.Text = 'Bağlantıyı yapıştırın. Yalnızca site adı kaydedilir. Aynı siteyi açan tüm programlar etkilenir.'
    if ($Site) {
        $ui.EditorTitle.Text = 'Düzenle'
        $ui.Domains.Text = $Site.Domains -join "`r`n"
        $ui.SiteName.Text = $Site.Name
        $ui.SaveSite.Content = 'Kaydet'
        $ui.SwapEntry.Visibility = 'Collapsed'
        $ui.RemoveSite.Visibility = 'Visible'
    } elseif ($Path) {
        $label = Get-AppLabel $Path
        $ui.SiteName.Text = $label.Substring(0,[Math]::Min($ui.SiteName.MaxLength,$label.Length))
        $ui.EditorTitle.Text = $ui.SiteName.Text
        $ui.EditorHelp.Text = 'Bu uygulamanın kullandığı adresleri seçin. Aynı adresleri açan diğer programlar da etkilenir.'
        $ui.AddressLabel.Text = 'Kendiniz de bağlantı yapıştırabilirsiniz'
        $ui.SwapEntry.Content = 'Uygulama değiştir'
    } else {
        $ui.EditorTitle.Text = 'Site ekle'
    }
    $script:InitialName = $ui.SiteName.Text
    $script:InitialDomains = $ui.Domains.Text
    $ui.SitesTab.IsChecked = $true
    $ui.PageScroll.ScrollToTop()
    if ($Path) { Start-Discovery } else { [void]$ui.Domains.Focus() }
}

function Confirm-SiteRemoval {
    return [Windows.MessageBox]::Show($win,"'$($script:Editing.Name)' bilgisayar genelindeki listeden çıkarılsın mı?",'JosqueDPI','YesNo','Question','No') -eq 'Yes'
}

function Save-Site([switch]$Remove) {
    try {
        $profiles = [Collections.Generic.List[SiteProfile]]::new($ui.SiteRows.ItemsSource)
        $index = -1
        if ($script:Editing) {
            $index = [array]::IndexOf([string[]]@($profiles | ForEach-Object Name),$script:Editing.Name)
            if ($index -lt 0) { throw 'Liste değişti. Düzenlemek istediğiniz kaydı yeniden açın.' }
        }
        if ($Remove) {
            if ($index -lt 0 -or -not (Confirm-SiteRemoval)) { return }
            $profiles.RemoveAt($index)
        } else {
            $site = [SiteProfile]::new()
            $addresses = @(ConvertTo-SiteAddress $ui.Domains.Text) + @(Get-CheckedAddresses)
            $site.Domains = [string[]]@($addresses | Sort-Object -Unique)
            if (-not $site.Domains.Length) { throw 'Bir adres seçin veya site bağlantısını yapıştırın.' }
            $site.Name = $ui.SiteName.Text.Trim()
            if (-not $site.Name) { $site.Name = $site.Domains[0].Substring(0,[Math]::Min($ui.SiteName.MaxLength,$site.Domains[0].Length)) }
            if ($index -ge 0) {
                $site.Enabled = $profiles[$index].Enabled
                $profiles[$index] = $site
            } else {
                $site.Enabled = $true
                $profiles.Add($site)
            }
        }
        if ($script:Dirty -and [Windows.MessageBox]::Show($win,'Bekleyen ayar değişiklikleri de uygulansın mı?','JosqueDPI','YesNo','Question','No') -ne 'Yes') { return }
        if (-not (Save-Configuration $script:Config.Active $profiles.ToArray())) { throw 'Kaydedilemedi. Seçimleriniz bu ekranda duruyor.' }
        Reset-SiteForm
        $ui.HomeTab.IsChecked = $true
        if (-not $script:Config.Active) { Set-Feedback 'Kaydedildi. Yönlendirme kapalı. Açmak için Başlat düğmesine basın.' }
        elseif ($Remove) { Set-Feedback 'Listeden çıkarıldı.' }
        else { Set-Feedback "$($site.Name) kaydedildi. Gerekirse açık uygulamayı yeniden başlatın." }
    } catch {
        $ui.InputError.Text = $_.Exception.GetBaseException().Message
        $ui.InputError.Visibility = 'Visible'
        $ui.InputError.BringIntoView()
    }
}

$ui.SiteRows.AddHandler([Windows.Controls.Primitives.ButtonBase]::ClickEvent, [Windows.RoutedEventHandler]{
    param($sender,$eventArgs)
    $button = $eventArgs.OriginalSource
    if ($button.Tag -eq 'ToggleSite') { Set-Dirty }
    if ($button.Tag -eq 'EditSite') { Open-SiteEditor -Site $button.DataContext }
})
$ui.SwapEntry.Add_Click({ Open-SiteEditor -Picker:($ui.Editor.Visibility -eq 'Visible') })
$ui.CancelSite.Add_Click({ Reset-SiteForm; $ui.HomeTab.IsChecked = $true })
$ui.SaveSite.Add_Click({ Save-Site })
$ui.RemoveSite.Add_Click({ Save-Site -Remove })

function Get-AppLabel([string]$Path) {
    $name = [IO.Path]::GetFileNameWithoutExtension($Path)
    if (-not $name) { return 'Uygulama' }
    return ($name.Substring(0,1).ToUpperInvariant() + $name.Substring(1))
}

function Show-Applications {
    $query = $ui.AppSearch.Text.Trim()
    $choices = @($script:Programs | Where-Object {
        if ($query) { [IO.Path]::GetFileName($_.Path).IndexOf($query,[StringComparison]::OrdinalIgnoreCase) -ge 0 }
        else { $_.Rank -lt 2 }
    })
    foreach ($app in $choices) {
        if ($app.Icon) { continue }
        try {
            $icon = [Drawing.Icon]::ExtractAssociatedIcon($app.Path)
            if ($icon) {
                try {
                    $app.Icon = [Windows.Interop.Imaging]::CreateBitmapSourceFromHIcon($icon.Handle,[Windows.Int32Rect]::Empty,[Windows.Media.Imaging.BitmapSizeOptions]::FromEmptyOptions())
                } finally { $icon.Dispose() }
            }
        } catch { } # Simge okunamasa da uygulama seçilebilir.
    }
    $ui.Processes.ItemsSource = $choices
    $ui.NoApps.Visibility = if ($choices.Count) { 'Collapsed' } else { 'Visible' }
    $ui.PickerScroll.ScrollToTop()
}

function Update-Processes {
    $programs = [Collections.Generic.Dictionary[string,object]]::new([StringComparer]::OrdinalIgnoreCase)
    foreach ($entry in $script:Apps) {
        try { $path = [AppProxy]::CheckPath($entry.Path) } catch { continue }
        $programs[$path] = [pscustomobject]@{ Path=$path; Label=(Get-AppLabel $path); Rank=0; Hint='Kayıtlı'; Icon=$null }
    }
    $session = [Diagnostics.Process]::GetCurrentProcess().SessionId
    foreach ($proc in Get-Process) {
        if ($proc.SessionId -ne $session) { continue }
        $path = $proc.Path
        if (-not $path -or $path -eq $Exe) { continue }
        try { $path = [AppProxy]::CheckPath($path) } catch { continue }
        $rank = if ($proc.MainWindowHandle -ne [IntPtr]::Zero) { 1 } else { 2 }
        if ($programs.ContainsKey($path) -and $programs[$path].Rank -le $rank) { continue }
        $programs[$path] = [pscustomobject]@{ Path=$path; Label=(Get-AppLabel $path); Rank=$rank; Hint='Çalışıyor'; Icon=$null }
    }
    $script:Programs = @($programs.Values | Sort-Object Rank,Label)
    Show-Applications
}

$findTimer = [Windows.Threading.DispatcherTimer]::new()
$findTimer.Interval = [TimeSpan]::FromMilliseconds(150)

function Stop-Discovery {
    $findTimer.Stop()
    if ($script:Finder) {
        $script:Finder.Dispose()
        $script:Finder = $null
    }
    $ui.Finding.Visibility = 'Collapsed'
    $ui.Suggest.IsEnabled = $true
}

function Show-Suggestions([string[]]$Names) {
    $checked = @(Get-CheckedAddresses)
    $ui.Suggestions.Children.Clear()
    foreach ($name in @($checked + $Names | Sort-Object -Unique)) {
        if (-not $name) { continue }
        $box = [Windows.Controls.CheckBox]::new()
        $box.Content = $name
        $box.IsChecked = $name -in $checked
        [void]$ui.Suggestions.Children.Add($box)
    }
    $ui.DiscoveryHint.Text = if ($ui.Suggestions.Children.Count) {
        'Yalnızca tanıdığınız adresleri işaretleyin. Aynı sunucudaki başka siteler de görünebilir.'
    } else {
        'Adres bulunamadı. Uygulamada bir sayfa açıp Tekrar bul düğmesine basın veya aşağıya bağlantı yapıştırın.'
    }
}

function Start-Discovery([bool]$WithPermission = $false) {
    Stop-Discovery
    $ui.InputError.Visibility = 'Collapsed'
    $ui.Finding.Visibility = 'Visible'
    $ui.DiscoveryHint.Text = 'Uygulamanın kullandığı adresler aranıyor…'
    $ui.Suggest.IsEnabled = $false
    $ui.Suggest.Content = 'Tekrar bul'
    $ui.Suggest.Tag = $false
    try {
        $script:Finder = [PowerShell]::Create()
        [void]$script:Finder.AddScript((Get-Command Find-AppSites).ScriptBlock.ToString()).AddArgument($script:AppPath).AddArgument($WithPermission)
        $script:Pending = $script:Finder.BeginInvoke()
        $findTimer.Start()
    } catch {
        Stop-Discovery
        $ui.DiscoveryHint.Text = 'Adresler okunamadı. Tekrar deneyin veya bağlantı yapıştırın.'
    }
}

$findTimer.Add_Tick({
    if (-not $script:Finder -or -not $script:Pending.IsCompleted) { return }
    try { Show-Suggestions @($script:Finder.EndInvoke($script:Pending)) }
    catch {
        if ($_.Exception.GetBaseException() -is [UnauthorizedAccessException]) {
            $ui.Suggest.Content = 'İzinle bul'
            $ui.Suggest.Tag = $true
            $ui.DiscoveryHint.Text = 'Windows adresleri göstermedi. Yalnızca bu arama için yönetici izni verebilir veya bağlantıyı yapıştırabilirsiniz.'
        } else {
            $ui.DiscoveryHint.Text = 'Adresler okunamadı. Tekrar deneyin veya bağlantı yapıştırın.'
        }
    }
    finally { Stop-Discovery }
})
$ui.Scan.Add_Click({ Update-Processes })
$ui.AppSearch.Add_TextChanged({ Show-Applications })
$ui.Processes.AddHandler([Windows.Controls.Button]::ClickEvent,[Windows.RoutedEventHandler]{
    param($sender,$eventArgs)
    Open-SiteEditor -Path $eventArgs.OriginalSource.DataContext.Path
})
$ui.Suggest.Add_Click({ Start-Discovery $ui.Suggest.Tag })

function Update-AppSelection {
    $item = $ui.AppList.SelectedItem
    $ui.Launch.IsEnabled = $ui.ForgetApp.IsEnabled = $ui.Chromium.IsEnabled = [bool]$item
    $ui.MakeGlobal.IsEnabled = [bool]$item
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
function Select-Application([switch]$GlobalMode) {
    try {
        $picker = [Microsoft.Win32.OpenFileDialog]::new()
        $picker.Filter = 'Windows uygulaması (*.exe)|*.exe'
        $picker.Title = 'Güvendiğiniz uygulamayı seçin'
        if (-not $picker.ShowDialog($win)) { return }
        $path = [AppProxy]::CheckPath($picker.FileName)
        if ($path -eq $Exe) { throw 'JosqueDPI yerine başka bir uygulama seçin.' }
        if ($GlobalMode) { Open-SiteEditor -Path $path; return }
        if ($path -in @($script:Apps | ForEach-Object Path)) { throw 'Bu dosya zaten listede.' }
        $name = [IO.Path]::GetFileName($path)
        $script:Apps.Add([pscustomobject]@{ Name=$name; Path=$path; Chromium=($name -match '^(chrome|msedge|brave|vivaldi|opera|discord|code)\.exe$') })
        Save-Apps
        $ui.AppList.SelectedIndex = $script:Apps.Count - 1
        Set-Feedback 'Uygulama eklendi. Hazır olduğunuzda Başlat düğmesini kullanın.'
    } catch { Show-Problem $_.Exception.GetBaseException().Message }
}
$ui.AddApp.Add_Click({ Select-Application })
$ui.ChooseExe.Add_Click({ Select-Application -GlobalMode })
$ui.MakeGlobal.Add_Click({
    try {
        if ($ui.AppList.SelectedItem) { Open-SiteEditor -Path ([AppProxy]::CheckPath($ui.AppList.SelectedItem.Path)) }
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
    $ui.EntryBar.Visibility = $ui.Sites.Visibility
    $ui.StatusBar.Visibility = if ($Name -eq 'Sites') { 'Collapsed' } else { 'Visible' }
    $ui.PageScroll.ScrollToTop()
    if (-not $script:Dirty) {
        $tips = @{
            Home='Yalnızca bir program için Tek uygulama bölümünü kullanın.'
            Apps='Listeden çıkarma işlemi diskteki dosyayı korur.'
            Test='Yalnızca etkin profiller kontrol edilir.'
            Log='Günlükler bu bilgisayarda tutulur.'
            Settings='Sistem ayarlarını uygulamak için yönetici izni gerekir.'
        }
        Set-Feedback $tips[$Name]
    }
    if ($Name -eq 'Log') { Update-Log }
    if ($Name -eq 'Sites' -and $ui.Picker.Visibility -eq 'Visible') { Update-Processes }
    if ($Name -eq 'Home') { Update-State }
}

foreach ($tab in $ui.Nav.Children) { $tab.Add_Checked({ Show-Page ($this.Name -replace 'Tab$','') }) }
$ui.GoSites.Add_Click({ Open-SiteEditor })
$ui.AddGlobal.Add_Click({ Open-SiteEditor -Picker })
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
        if ($script:Dirty -or (Test-EditorChanged)) { Show-JosquePanel }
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

$win.Add_Closed({ $checkTimer.Stop(); Stop-Discovery })
$win.Add_Closing({
    param($sender,$closing)
    if ($script:Tray -and $script:Tray.Visible -and -not $script:ExitPanel) {
        $closing.Cancel = $true
        $win.Hide()
        return
    }
    if (($script:Dirty -or (Test-EditorChanged)) -and (Test-Path -LiteralPath $Exe)) {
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
    Show-Page Home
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
