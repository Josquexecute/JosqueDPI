#Requires -Version 5.1
[CmdletBinding()]
param([switch]$CheckSuggestions, [switch]$Installed)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PanelFixture.ps1')
function Find-Button($Node,[string]$Tag) {
    if ($Node -is [Windows.Controls.Primitives.ButtonBase] -and (!$Tag -or $Node.Tag -eq $Tag)) { return $Node }
    for ($i=0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($Node); $i++) {
        $found = Find-Button ([Windows.Media.VisualTreeHelper]::GetChild($Node,$i)) $Tag
        if ($found) { return $found }
    }
}
function Wait-Discovery {
    Wait-PanelCondition { -not (Get-PanelField search) }
    if (-not $ui.Suggest.IsEnabled -or $ui.Finding.IsVisible -or $ui.Finding.IsIndeterminate) { throw 'Adres araması tamamlanmadı.' }
}
function Set-TestApp([string]$Path) {
    $item = [Activator]::CreateInstance($panelType.GetNestedType('SavedApp','NonPublic'))
    $item.Path = [AppProxy]::CheckPath($Path)
    $list = [Array]::CreateInstance($item.GetType(),1)
    $list[0] = $item
    Invoke-PanelMethod SaveApps @($list,$item)
}

$win.Show()
try {
    if (-not $ui.Roblox.IsVisible -or -not $ui.Roblox.IsChecked) { throw 'Eski Roblox profili kayboldu.' }
    foreach ($enabled in @($false,$true)) {
        Invoke-TestClick $ui.Roblox
        Invoke-TestClick $ui.Apply
        if (-not $ui.Roblox.IsVisible -or (Get-PanelField config).Roblox -ne $enabled) { throw 'Eski Roblox anahtarı korunmadı.' }
    }
    [IO.File]::WriteAllText($SettingsFile,[Settings]::NewInstallation($false,$false).ToJson())
    $ui.Result.Text = 'Önceki ölçüm'
    $ui.SaveReport.IsEnabled = $true
    Invoke-PanelMethod ReadSettings
    if ($ui.SaveReport.IsEnabled -or $ui.Result.Text -ne 'Yönlendirme kapalı' -or $ui.TestRows.Children.Count -or
        (Get-PanelField report) -or $ui.GoTest.IsEnabled -or $ui.Check.IsEnabled) { throw 'Önceki rapor veya duraklatılmış test durumu hatalı.' }
    Invoke-TestClick $ui.Discord
    if ($ui.Power.IsEnabled) { throw 'Bekleyen tercihle yönlendirme açılamamalı.' }
    Invoke-TestClick $ui.Apply
    if ($ui.Power.IsEnabled -or $ui.GoTest.IsEnabled -or $ui.Check.IsEnabled -or $ui.Feedback.Text -like '*Başlat*') { throw 'Profil yokken Başlat veya kontrol etkin.' }
    Invoke-TestClick $ui.Discord
    Invoke-TestClick $ui.Apply
    if (-not $ui.Power.IsEnabled -or $ui.Check.IsEnabled) { throw 'Bir profil varken Başlat etkin olmalı, test kapalı kalmalı.' }
    if (-not $ui.Discord.IsVisible -or -not $ui.Discord.IsChecked -or $ui.Roblox.IsVisible -or $ui.SiteRows.Items.Count) {
        throw 'Yeni kurulumda yalnızca Discord görünmeli.'
    }
    'PASS  Eski kurulumun Roblox tercihi korundu, yeni kurulumda yalnızca Discord var'
    Invoke-TestClick $ui.GoSites
    if (-not $ui.Editor.IsVisible -or $ui.Discovery.IsVisible) { throw 'Site formu açılmadı.' }
    foreach ($invalid in @('','localhost','https://127.0.0.1/path','https://user:pass@example.org/','https://discord.com/app')) {
        $ui.Domains.Text = $invalid
        Invoke-TestClick $ui.SaveSite
        if (-not $ui.InputError.IsVisible -or (Get-PanelField config).Sites.Count -or $ui.Domains.Text -ne $invalid) { throw "Geçersiz kayıt: $invalid" }
    }
    $ui.Domains.Text = 'https://WWW.EXAMPLE.ORG/path?x=1,2#part'
    [IO.File]::AppendAllText($SettingsFile,' ')
    $newHash = (Get-FileHash -LiteralPath $SettingsFile).Hash
    Invoke-TestClick $ui.SaveSite
    if (-not $ui.InputError.IsVisible -or (Get-FileHash -LiteralPath $SettingsFile).Hash -ne $newHash -or
        -not (Invoke-PanelMethod EditorChanged)) { throw 'Eşzamanlı yazma koruması çalışmadı.' }
    Invoke-PanelMethod ReadSettings
    $script:failApply = $true
    Invoke-TestClick $ui.SaveSite
    if (-not $ui.InputError.IsVisible -or -not (Invoke-PanelMethod EditorChanged) -or $ui.SiteRows.Items.Count) { throw 'Başarısız uygulamada taslak korunmadı.' }
    $script:failApply = $false
    Invoke-TestClick $ui.SaveSite
    if ((Get-PanelField config).Active -or (Get-PanelField config).Sites[0].Name -ne 'www.example.org' -or (Get-PanelField config).Sites[0].Domains[0] -ne 'www.example.org' -or
        -not $ui.Home.IsVisible -or $ui.Apply.IsVisible) { throw "Otomatik ad veya kayıt hatalı. $($ui.InputError.Text)" }
    $win.UpdateLayout()
    Invoke-TestClick (Find-Button $ui.SiteRows 'ToggleSite')
    if (-not $ui.Apply.IsVisible -or $ui.SiteRows.Items[0].Enabled -or -not (Get-PanelField config).Sites[0].Enabled) { throw 'Özel kaydın anahtarı çalışmadı.' }
    Invoke-TestClick $ui.Apply
    if ((Get-PanelField config).Sites[0].Enabled -or $ui.Apply.IsVisible) { throw 'Anahtar kaydedilmedi.' }
    $win.UpdateLayout()
    Invoke-TestClick (Find-Button $ui.SiteRows 'EditSite')
    $ui.SiteName.Text = 'Roblox'
    $ui.Domains.Text = "api.example.org, WWW.EXAMPLE.ORG, api.example.org`r`nwww.roblox.com/test"
    Invoke-TestClick $ui.SaveSite
    $profile = (Get-PanelField config).Sites[0]
    if ($profile.Name -ne 'Roblox' -or $profile.Domains.Count -ne 3 -or $profile.Enabled -or
        $null -ne (Get-PanelField config).Roblox -or $ui.Roblox.IsVisible) { throw "Düzenleme hatalı. $($ui.InputError.Text)" }
    $win.UpdateLayout()
    Invoke-TestClick (Find-Button $ui.SiteRows 'ToggleSite')
    Invoke-TestClick $ui.Apply
    if ('www.roblox.com' -notin (Get-PanelField config).CheckHosts() -or [JosqueRoutes]::Matches('auth.roblox.com',(Get-PanelField config).Namespaces())) {
        throw 'Elle eklenen Roblox adresi tam eşleşmeli.'
    }
    $win.UpdateLayout()
    Invoke-TestClick (Find-Button $ui.SiteRows 'EditSite')
    Invoke-TestClick $ui.RemoveSite
    if ((Get-PanelField config).Sites.Count -ne 1 -or -not $ui.Editor.IsVisible) { throw 'Onaysız silindi.' }
    $script:confirmed = $true
    Invoke-TestClick $ui.RemoveSite
    if ((Get-PanelField config).Sites.Count -or $ui.SiteRows.Items.Count -or $ui.Roblox.IsVisible -or (Get-PanelField config).CheckHosts().Count -ne 4) { throw 'Listeden çıkarılamadı.' }
    'PASS  Adres doğrulama, bağlantıdan ad alma, taslak, ekleme, aç/kapat, düzenleme, onaylı silme'

    $ui.AppsTab.IsChecked = $true
    $path = Join-Path $testDir 'curl.exe'
    Copy-Item -LiteralPath (Join-Path ([Environment]::SystemDirectory) 'curl.exe') -Destination $path
    Set-TestApp $path
    $ui.AppList.SelectedIndex = 0
    if (-not $ui.Launch.IsEnabled -or -not $ui.MakeGlobal.IsEnabled) { throw 'Uygulama düğmeleri kapalı.' }
    Invoke-TestClick $ui.Chromium
    if (-not ([IO.File]::ReadAllText($AppFile) | ConvertFrom-Json).Chromium) { throw 'Başlatma ayarı kaydedilmedi.' }
    Invoke-TestClick $ui.MakeGlobal
    if (-not $ui.Discovery.IsVisible -or (Get-PanelField selectedPath) -ne $path) { throw 'Tek uygulamadan genele geçilemedi.' }
    Invoke-TestClick $ui.CancelSite
    if ((Get-PanelField search) -or $ui.Finding.IsIndeterminate -or $ui.Finding.IsVisible) { throw 'Arama veya animasyonu durmadı.' }
    Invoke-TestClick $ui.AddGlobal
    Wait-PanelCondition { $ui.Scan.IsEnabled }
    if ($ui.Processes.Items[0].Path -ne $path -or -not $ui.Picker.IsVisible) { throw 'Kayıtlı uygulama ilk sırada değil.' }
    $ui.AppSearch.Text = [guid]::NewGuid().ToString('N')
    if (-not $ui.NoApps.IsVisible) { throw 'Boş liste açıklaması yok.' }
    $ui.AppSearch.Text = 'curl'
    $win.UpdateLayout()
    $oldApps = [IO.File]::ReadAllText($AppFile)
    Invoke-TestClick (Find-Button $ui.Processes 'SaveApp')
    $win.UpdateLayout()
    if (-not $ui.Home.IsVisible -or $ui.HomeApps.Items.Count -ne 1 -or $ui.HomeApps.Items[0].Label -ne 'Curl' -or
        (Get-PanelField search) -or [IO.File]::ReadAllText($AppFile) -cne $oldApps) { throw 'Kayıtlı uygulama tekrar yazıldı veya adres araması başladı.' }
    Invoke-TestClick (Find-Button $ui.HomeApps 'ManageApp')
    if (!$ui.Apps.IsVisible -or !$ui.Chromium.IsChecked -or $ui.ExePath.Text -ne $path) { throw 'Bağlantı üzerinden doğru uygulama seçilemedi.' }
    Invoke-TestClick $ui.AddGlobal
    Wait-PanelCondition { $ui.Scan.IsEnabled }
    $ui.AppSearch.Text = 'curl'
    $win.UpdateLayout()
    Invoke-TestClick (Find-Button $ui.Processes 'ChooseAddresses')
    Wait-Discovery
    if ($ui.DiscoveryHint.Text -notlike 'Adres bulunamadı*' -or $ui.EditorTitle.Text -ne 'Curl') { throw "Boş öneri ekranı hatalı. $($ui.DiscoveryHint.Text)" }
    Invoke-TestClick $ui.SaveSite
    if (!$ui.InputError.IsVisible -or $ui.SiteRows.Items.Count) { throw 'Adres seçmeden bilgisayar genelinde kural eklendi.' }
    Invoke-PanelMethod ShowSuggestions (,[string[]]@('example.org','sample.example.org'))
    Invoke-TestClick $ui.Suggestions.Children[1]
    Invoke-PanelMethod ShowSuggestions (,[string[]]@('example.org'))
    if ((Invoke-PanelMethod CheckedAddresses) -ne 'sample.example.org') { throw 'Yenileme seçimi değiştirdi.' }
    Invoke-TestClick $ui.SaveSite
    if ((Get-PanelField config).Sites[0].Name -ne 'Curl' -or ((Get-PanelField config).Sites[0].Domains -join ',') -ne 'sample.example.org') { throw 'Seçili adresler kaydedilmedi.' }
    $ui.AppsTab.IsChecked = $true
    Invoke-TestClick $ui.ForgetApp
    if ($ui.HomeApps.Items.Count -or $ui.AppList.Items.Count -or ([IO.File]::ReadAllText($AppFile) | ConvertFrom-Json).Length -ne 0 -or (Get-PanelField config).Sites.Count -ne 1) { throw 'Listeler bağımsız değil.' }
    'PASS  Kayıtlı uygulama, geçiş, arama, boş sonuç, yenileme, seçim ve bağımsız listeler'
    $ui.LogTab.IsChecked = $true
    if (-not $ui.LogText.Text.Length) { throw 'Günlük sekmesi boş.' }
    Wait-PanelCondition { $ui.Log.RenderTransform.Value.OffsetY -eq 0 }
    if ($ui.Finding.IsIndeterminate) { throw 'Panel boşta animasyon çalıştırıyor.' }
    'PASS  Ayar değişiminde raporu temizleme, eşzamanlı yazma koruması ve arama iptali'

    $runningPath = (Get-Process -Id $PID).Path
    $before = [IO.File]::ReadAllText($SettingsFile)
    Invoke-TestClick $ui.AddGlobal
    Wait-PanelCondition { $ui.Scan.IsEnabled }
    $ui.AppSearch.Text = 'powershell.exe'
    $win.UpdateLayout()
    $row = @($ui.Processes.Items | Where-Object Path -eq $runningPath)[0]
    if (!$row) { throw 'Çalışan test uygulaması bulunamadı.' }
    Invoke-TestClick (Find-Button $ui.Processes.ItemContainerGenerator.ContainerFromItem($row) 'SaveApp')
    $win.UpdateLayout()
    if (!$ui.Home.IsVisible -or $ui.Editor.IsVisible -or $ui.HomeApps.Items.Count -ne 1 -or $ui.HomeApps.Items[0].Path -ne $runningPath -or
        (Get-PanelField search) -or [IO.File]::ReadAllText($SettingsFile) -cne $before) { throw 'Uygulama seçimi doğrudan Bağlantı listesine eklenmedi.' }
    Invoke-TestClick (Find-Button $ui.HomeApps 'ManageApp')
    Invoke-TestClick $ui.Chromium
    Invoke-TestClick $ui.HomeTab
    $win.UpdateLayout()
    Invoke-TestClick (Find-Button $ui.HomeApps 'LaunchApp')
    if ($ui.Feedback.Text -notlike '*açık. Tamamen kapatıp*') { throw 'Çalışan tarayıcı uyarısı yok.' }
    'PASS  Adres girmeden Bağlantı listesine ekleme, yönetme ve açık tarayıcı uyarısı'
    Set-TestApp $runningPath.ToUpperInvariant()
    Invoke-TestClick $ui.AddGlobal
    Wait-PanelCondition { $ui.Scan.IsEnabled }
    $ui.AppSearch.Text = 'powershell.exe'
    $matching = @($ui.Processes.Items | Where-Object Path -eq $runningPath)
    if ($matching.Count -ne 1 -or $matching[0].Rank -ne 0) { throw 'Kayıtlı ve çalışan uygulama gruplanamadı.' }
    if ($CheckSuggestions) {
        $connection = [Net.Sockets.TcpClient]::new()
        try {
            $connection.Connect('www.iana.org',443)
            $win.UpdateLayout()
            Invoke-TestClick (Find-Button $ui.Processes 'ChooseAddresses')
            Wait-Discovery
            if (Get-PanelField askPermission) {
                if ($ui.Suggest.Content -ne 'İzinle bul' -or $ui.Suggestions.Children.Count) { throw 'İzin gereksinimi belirtilmedi.' }
                $ui.Domains.Text = 'https://www.iana.org/manual'
                Invoke-TestClick $ui.SaveSite
                if ((Get-PanelField config).Sites[-1].Domains[0] -ne 'www.iana.org') { throw 'Elle eklenemedi.' }
                'PASS  İzin seçeneği ve elle ekleme. Windows DNS önbelleğine erişim kısıtlı, canlı öneri sınanamadı.'
                return
            }
            $choice = $ui.Suggestions.Children | Where-Object Content -eq 'www.iana.org'
            if (-not $choice -or (Invoke-PanelMethod CheckedAddresses)) { throw "Öneriler hatalı. $($ui.DiscoveryHint.Text)" }
            Invoke-TestClick $choice
            Invoke-TestClick $ui.Suggest
            Wait-Discovery
            if ((Invoke-PanelMethod CheckedAddresses) -ne 'www.iana.org') { throw 'Öneri seçimi başarısız.' }
            'PASS  Çalışan uygulamadan canlı HTTPS adresi bulma ve seçimi koruma'
            $principal = [Security.Principal.WindowsPrincipal]::new([Security.Principal.WindowsIdentity]::GetCurrent())
            if ($principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
                Invoke-TestClick ($ui.Suggestions.Children | Where-Object Content -eq 'www.iana.org')
                Invoke-PanelMethod StartDiscovery @($true)
                Wait-Discovery
                if ('www.iana.org' -notin $ui.Suggestions.Children.Content) { throw 'Yardımcı işlem sonuç döndürmedi.' }
                'PASS  İzinli arama işleminden sonuç okuma'
            }
        } finally { $connection.Dispose() }
    }
} finally {
    Close-PanelTest
    if (Test-Path -LiteralPath (Join-Path $testDir 'curl.exe')) { Remove-Item -LiteralPath (Join-Path $testDir 'curl.exe') }
}
