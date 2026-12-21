#Requires -Version 5.1
[CmdletBinding()]
param([switch]$CheckSuggestions, [switch]$Installed)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$testDir = Join-Path $root ('.local\panel-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($testDir)
$source = if ($Installed) { Join-Path $env:ProgramFiles 'JosqueDPI' } else { $root }
. (Join-Path $source 'JosqueDPI.ps1')
$AppDir = $testDir
$AppFile = Join-Path $testDir 'apps.json'
$script:Apps.Clear()
$SettingsFile = Join-Path $testDir 'settings.json'
[IO.File]::WriteAllText($SettingsFile,'{"Discord":true,"Roblox":true,"Active":false,"Mode":"auto","Sites":[]}')
Read-Configuration

function Show-Problem([string]$Message) { throw $Message }
function Confirm-SiteRemoval { return $script:confirmed }
function Invoke-Manager([string]$Options) {
    if ($script:failApply) { return $false }
    if ($Options -notmatch "^-Action Apply -Expected $script:StateKey -Configuration (\S+)$") { throw 'Beklenmeyen yönetici çağrısı.' }
    [IO.File]::WriteAllBytes($SettingsFile,[Convert]::FromBase64String($Matches[1]))
    return $true
}
function Invoke-TestClick($Control) {
    $Control.GetType().GetMethod('OnClick',[Reflection.BindingFlags]'NonPublic,Instance').Invoke($Control,@())
}
function Find-Button($Node,[string]$Tag) {
    if ($Node -is [Windows.Controls.Primitives.ButtonBase] -and (!$Tag -or $Node.Tag -eq $Tag)) { return $Node }
    for ($i=0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($Node); $i++) {
        $found = Find-Button ([Windows.Media.VisualTreeHelper]::GetChild($Node,$i)) $Tag
        if ($found) { return $found }
    }
}
function Wait-Discovery {
    $watch = [Diagnostics.Stopwatch]::StartNew()
    while ($script:Finder -and $watch.Elapsed.TotalSeconds -lt 12) {
        [void]$win.Dispatcher.Invoke([action]{},'ApplicationIdle')
        Start-Sleep -Milliseconds 40
    }
    if ($script:Finder -or -not $ui.Suggest.IsEnabled -or $ui.Finding.IsVisible) { throw 'Adres araması tamamlanmadı.' }
}

$win.ShowActivated = $win.ShowInTaskbar = $false
$win.Opacity = 0
$win.Show()
try {
    if (-not $ui.Roblox.IsVisible -or -not $ui.Roblox.IsChecked) { throw 'Eski Roblox profili kayboldu.' }
    foreach ($enabled in @($false,$true)) {
        Invoke-TestClick $ui.Roblox
        Invoke-TestClick $ui.Apply
        if (-not $ui.Roblox.IsVisible -or $script:Config.Roblox -ne $enabled) { throw 'Eski Roblox anahtarı korunmadı.' }
    }
    [IO.File]::WriteAllText($SettingsFile,[Settings]::NewInstallation($false,$false).ToJson())
    Read-Configuration
    if (-not $ui.Discord.IsVisible -or -not $ui.Discord.IsChecked -or $ui.Roblox.IsVisible -or $ui.SiteRows.Items.Count) {
        throw 'Yeni kurulumda yalnızca Discord görünmeli.'
    }
    'PASS  Eski kurulumun Roblox tercihi korundu, yeni kurulumda yalnızca Discord var'
    Invoke-TestClick $ui.GoSites
    if (-not $ui.Editor.IsVisible -or $ui.Discovery.IsVisible) { throw 'Site formu açılmadı.' }
    foreach ($invalid in @('','localhost','https://127.0.0.1/path','https://user:pass@example.org/','https://discord.com/app')) {
        $ui.Domains.Text = $invalid
        Invoke-TestClick $ui.SaveSite
        if (-not $ui.InputError.IsVisible -or $script:Config.Sites.Count -or $ui.Domains.Text -ne $invalid) { throw "Geçersiz kayıt: $invalid" }
    }
    $ui.Domains.Text = 'https://WWW.EXAMPLE.ORG/path?x=1,2#part'
    $script:failApply = $true
    Invoke-TestClick $ui.SaveSite
    if (-not $ui.InputError.IsVisible -or -not (Test-EditorChanged) -or $ui.SiteRows.Items.Count) { throw 'Başarısız uygulamada taslak korunmadı.' }
    $script:failApply = $false
    Invoke-TestClick $ui.SaveSite
    if ($script:Config.Active -or $script:Config.Sites[0].Name -ne 'www.example.org' -or $script:Config.Sites[0].Domains[0] -ne 'www.example.org' -or
        -not $ui.Home.IsVisible -or $ui.Apply.IsVisible) { throw "Otomatik ad veya kayıt hatalı. $($ui.InputError.Text)" }
    $win.UpdateLayout()
    Invoke-TestClick (Find-Button $ui.SiteRows 'ToggleSite')
    if (-not $ui.Apply.IsVisible -or $ui.SiteRows.Items[0].Enabled -or -not $script:Config.Sites[0].Enabled) { throw 'Özel kaydın anahtarı çalışmadı.' }
    Invoke-TestClick $ui.Apply
    if ($script:Config.Sites[0].Enabled -or $ui.Apply.IsVisible) { throw 'Anahtar kaydedilmedi.' }
    $win.UpdateLayout()
    Invoke-TestClick (Find-Button $ui.SiteRows 'EditSite')
    $ui.SiteName.Text = 'Roblox'
    $ui.Domains.Text = "api.example.org, WWW.EXAMPLE.ORG, api.example.org`r`nwww.roblox.com/test"
    Invoke-TestClick $ui.SaveSite
    $profile = $script:Config.Sites[0]
    if ($profile.Name -ne 'Roblox' -or $profile.Domains.Count -ne 3 -or $profile.Enabled -or
        $null -ne $script:Config.Roblox -or $ui.Roblox.IsVisible) { throw "Düzenleme hatalı. $($ui.InputError.Text)" }
    $win.UpdateLayout()
    Invoke-TestClick (Find-Button $ui.SiteRows 'ToggleSite')
    Invoke-TestClick $ui.Apply
    if ('www.roblox.com' -notin $script:Config.CheckHosts() -or [JosqueRoutes]::Matches('auth.roblox.com',$script:Config.Namespaces())) {
        throw 'Elle eklenen Roblox adresi tam eşleşmeli.'
    }
    $win.UpdateLayout()
    Invoke-TestClick (Find-Button $ui.SiteRows 'EditSite')
    Invoke-TestClick $ui.RemoveSite
    if ($script:Config.Sites.Count -ne 1 -or -not $ui.Editor.IsVisible) { throw 'Onaysız silindi.' }
    $script:confirmed = $true
    Invoke-TestClick $ui.RemoveSite
    if ($script:Config.Sites.Count -or $ui.SiteRows.Items.Count -or $ui.Roblox.IsVisible -or $script:Config.CheckHosts().Count -ne 4) { throw 'Listeden çıkarılamadı.' }
    'PASS  Adres doğrulama, bağlantıdan ad alma, taslak, ekleme, aç/kapat, düzenleme, onaylı silme'

    $ui.AppsTab.IsChecked = $true
    $path = Join-Path $testDir 'curl.exe'
    Copy-Item -LiteralPath (Join-Path ([Environment]::SystemDirectory) 'curl.exe') -Destination $path
    $script:Apps.Add([pscustomobject]@{ Name='curl.exe'; Path=[AppProxy]::CheckPath($path); Chromium=$false })
    Save-Apps
    $ui.AppList.SelectedIndex = 0
    if (-not $ui.Launch.IsEnabled -or -not $ui.MakeGlobal.IsEnabled) { throw 'Uygulama düğmeleri kapalı.' }
    Invoke-TestClick $ui.Chromium
    if (-not ([IO.File]::ReadAllText($AppFile) | ConvertFrom-Json).Chromium) { throw 'Başlatma ayarı kaydedilmedi.' }
    Invoke-TestClick $ui.MakeGlobal
    if (-not $ui.Discovery.IsVisible -or $script:AppPath -ne $path) { throw 'Tek uygulamadan genele geçilemedi.' }
    Invoke-TestClick $ui.CancelSite
    if ($script:Finder) { throw 'Arama durmadı.' }
    Invoke-TestClick $ui.AddGlobal
    if ($ui.Processes.Items[0].Path -ne $path -or -not $ui.Picker.IsVisible) { throw 'Kayıtlı uygulama ilk sırada değil.' }
    $ui.AppSearch.Text = [guid]::NewGuid().ToString('N')
    if (-not $ui.NoApps.IsVisible) { throw 'Boş liste açıklaması yok.' }
    $ui.AppSearch.Text = 'curl'
    $win.UpdateLayout()
    Invoke-TestClick (Find-Button $ui.Processes)
    Wait-Discovery
    if ($ui.DiscoveryHint.Text -notlike 'Adres bulunamadı*' -or $ui.EditorTitle.Text -ne 'Curl') { throw "Boş öneri ekranı hatalı. $($ui.DiscoveryHint.Text)" }
    Show-Suggestions @('example.org','sample.example.org')
    Invoke-TestClick $ui.Suggestions.Children[1]
    Show-Suggestions @('example.org')
    if ((Get-CheckedAddresses) -ne 'sample.example.org') { throw 'Yenileme seçimi değiştirdi.' }
    Invoke-TestClick $ui.SaveSite
    if ($script:Config.Sites[0].Name -ne 'Curl' -or ($script:Config.Sites[0].Domains -join ',') -ne 'sample.example.org') { throw 'Seçili adresler kaydedilmedi.' }
    $ui.AppsTab.IsChecked = $true
    Invoke-TestClick $ui.ForgetApp
    if ($script:Apps.Count -or ([IO.File]::ReadAllText($AppFile) | ConvertFrom-Json).Length -ne 0 -or $script:Config.Sites.Count -ne 1) { throw 'Listeler bağımsız değil.' }
    'PASS  Kayıtlı uygulama, geçiş, arama, boş sonuç, yenileme, seçim ve bağımsız listeler'
    $ui.LogTab.IsChecked = $true
    if (-not $ui.LogText.Text.Length) { throw 'Günlük sekmesi boş.' }

    $runningPath = (Get-Process -Id $PID).Path
    $script:Apps.Add([pscustomobject]@{ Name='powershell.exe'; Path=$runningPath.ToUpperInvariant(); Chromium=$false })
    Invoke-TestClick $ui.AddGlobal
    $ui.AppSearch.Text = 'powershell.exe'
    $matching = @($ui.Processes.Items | Where-Object Path -eq $runningPath)
    if ($matching.Count -ne 1 -or $matching[0].Rank -ne 0) { throw 'Kayıtlı ve çalışan uygulama gruplanamadı.' }
    if ($CheckSuggestions) {
        $connection = [Net.Sockets.TcpClient]::new()
        try {
            $connection.Connect('www.iana.org',443)
            Open-SiteEditor -Path $runningPath
            Wait-Discovery
            if ($ui.Suggest.Tag) {
                if ($ui.Suggest.Content -ne 'İzinle bul' -or $ui.Suggestions.Children.Count) { throw 'İzin gereksinimi belirtilmedi.' }
                $ui.Domains.Text = 'https://www.iana.org/manual'
                Invoke-TestClick $ui.SaveSite
                if ($script:Config.Sites[-1].Domains[0] -ne 'www.iana.org') { throw 'Elle eklenemedi.' }
                'PASS  İzin seçeneği ve elle ekleme. Windows DNS önbelleğine erişim kısıtlı, canlı öneri sınanamadı.'
                return
            }
            $choice = $ui.Suggestions.Children | Where-Object Content -eq 'www.iana.org'
            if (-not $choice -or (Get-CheckedAddresses)) { throw "Öneriler hatalı. $($ui.DiscoveryHint.Text)" }
            Invoke-TestClick $choice
            Invoke-TestClick $ui.Suggest
            Wait-Discovery
            if ((Get-CheckedAddresses) -ne 'www.iana.org') { throw 'Öneri seçimi başarısız.' }
            'PASS  Çalışan uygulamadan canlı HTTPS adresi bulma ve seçimi koruma'
        } finally { $connection.Dispose() }
    }
} finally {
    Reset-SiteForm
    $script:Dirty = $false
    $win.Close()
    if (Test-Path -LiteralPath (Join-Path $testDir 'curl.exe')) { Remove-Item -LiteralPath (Join-Path $testDir 'curl.exe') }
}
