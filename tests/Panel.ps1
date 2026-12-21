#Requires -Version 5.1
[CmdletBinding()]
param([switch]$CheckSuggestions)
$ErrorActionPreference = 'Stop'
$testDir = Join-Path (Split-Path $PSScriptRoot -Parent) ('.local\panel-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($testDir)
$env:LOCALAPPDATA = $testDir
$main = Join-Path $env:ProgramFiles 'JosqueDPI\JosqueDPI.ps1'
. $main
function Show-Problem([string]$Message) { throw $Message }
function Invoke-TestClick($Control) {
    $Control.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
}

$ui.SitesTab.IsChecked = $true
$ui.SiteName.Text = 'Özel site'
$ui.Domains.Text = "api.example.org, WWW.EXAMPLE.ORG, api.example.org"
Invoke-TestClick $ui.SaveSite
if ($script:Sites[-1].Domains.Count -ne 2 -or $ui.Apply.Visibility -ne 'Visible') { throw 'Profil eklenemedi.' }
$ui.SiteList.SelectedIndex = $script:Sites.Count - 1
$ui.SiteName.Text = 'İkinci ad'
Invoke-TestClick $ui.SaveSite
if ($script:Sites[-1].Name -ne 'İkinci ad') { throw 'Değişiklik kaydedilemedi.' }
$ui.SiteList.SelectedIndex = $script:Sites.Count - 1
Invoke-TestClick $ui.RemoveSite
if ($script:Sites.Count -ne $script:Config.Sites.Length) { throw 'Profil çıkarılamadı.' }
'PASS  Özel profil ekleme, düzenleme, silme'
$ui.AppsTab.IsChecked = $true
$AppDir = $testDir
$AppFile = Join-Path $testDir 'apps.json'
$script:Apps.Clear()
$path = [AppProxy]::CheckPath((Join-Path ([Environment]::SystemDirectory) 'curl.exe'))
$script:Apps.Add([pscustomobject]@{ Name='curl.exe'; Path=$path; Chromium=$false })
Save-Apps
$ui.AppList.SelectedIndex = 0
if (-not $ui.Launch.IsEnabled) { throw 'Başlatma düğmesi kapalı.' }
$ui.Chromium.IsChecked = $true
Invoke-TestClick $ui.Chromium
if (-not ([IO.File]::ReadAllText($AppFile) | ConvertFrom-Json).Chromium) { throw 'Başlatma ayarı kaydedilmedi.' }
Invoke-TestClick $ui.ForgetApp
if ($script:Apps.Count -or ([IO.File]::ReadAllText($AppFile) | ConvertFrom-Json).Length -ne 0) { throw 'Uygulama çıkarılamadı.' }
'PASS  Uygulama listesi, başlatma seçeneği ve listeden çıkarma'
$ui.LogTab.IsChecked = $true
if (-not $ui.LogText.Text.Length) { throw 'Günlük sekmesi boş.' }
if ($CheckSuggestions) {
    $ui.SitesTab.IsChecked = $true
    $ui.Processes.SelectedItem = @($ui.Processes.Items | Where-Object Id -eq $PID)[0]
    $connection = [Net.Sockets.TcpClient]::new()
    try {
        $connection.Connect('www.iana.org',443)
        Invoke-TestClick $ui.Suggest
        if (-not $ui.Suggestions.Items.Contains('www.iana.org')) { throw 'DNS önerisi yok. Erişimi ve Windows DNS önbelleğini kontrol edin.' }
        $ui.Suggestions.SelectedItem = 'www.iana.org'
        Invoke-TestClick $ui.AddSuggestion
        if ($ui.Domains.Text -ne 'www.iana.org') { throw 'Öneri seçimi başarısız.' }
        'PASS  Çalışan uygulamadan alan adı önerme ve tek adres seçimi'
    } finally { $connection.Dispose() }
}
$script:Dirty = $false
$win.Close()
