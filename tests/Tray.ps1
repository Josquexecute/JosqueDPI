#Requires -Version 5.1
[CmdletBinding()]
param([switch]$Installed)
$ErrorActionPreference = 'Stop'
$before = (Get-Service JosqueDPI).Status
. (Join-Path $PSScriptRoot 'PanelFixture.ps1')
$script:closedCount = 0
$win.Add_Closed({ $script:closedCount++ })
try {
    Invoke-PanelMethod StartTray
    $timer = [Windows.Threading.DispatcherTimer]::new()
    $panelType.GetField('updateTimer',$flags).SetValue($panel,$timer)
    foreach ($minutes in 2,10,30,30,60,2) {
        Invoke-PanelMethod ScheduleUpdate @(($minutes -ne 60))
        if (!$timer.IsEnabled -or $timer.Interval.TotalMinutes -ne $minutes) { throw 'Otomatik güncelleme süresi hatalı.' }
        $timer.Stop()
    }
    Invoke-PanelMethod StopUpdates
    if ($timer.IsEnabled -or (Get-PanelField updateTimer)) { throw 'Güncelleme durmadı.' }
    if ($Installed) {
        Invoke-TestClick $ui.AutoUpdate
        Wait-PanelCondition { !(Get-PanelField updating) }
        if ((Get-PanelField updateTimer).Interval.TotalMinutes -ne 60 -or !$ui.UpdateCheck.IsEnabled -or
            $ui.UpdateNote.Text -notlike 'En güncel*') {throw $ui.UpdateNote.Text}
        Invoke-TestClick $ui.AutoUpdate
        if (Get-PanelField updateTimer) { throw 'Otomatik güncelleme kapatılamadı.' }
        'PASS  Kurulu panel gizliyken gerçek otomatik GitHub kontrolü ve kapatma (yalıtılmış tercihler)'
    }
    $tray = Get-PanelField tray
    if ($win.IsVisible -or !$tray.Visible) { throw 'Oturum başlangıcında yalnızca simge görünmeli.' }
    $startup=$assembly.GetType('PanelStartup').GetField('Command',[Reflection.BindingFlags]'NonPublic,Static').GetValue($null)
    if ($startup -ne ('"'+$env:ProgramFiles+'\JosqueDPI\JosqueDPI.exe" --tray')) { throw 'Başlangıç komutu hatalı.' }
    $tray.ContextMenuStrip.Items[0].PerformClick()
    if (!$win.IsVisible) { throw 'Oturum başlangıcından sonra panel açılamadı.' }
    Invoke-TestClick $ui.GoSites
    $ui.SiteName.Text = 'Kaydedilmemiş profil'
    $ui.Domains.Text = 'https://example.org/path'
    Invoke-TestClick $ui.Discord
    $win.Close()
    if ($win.IsVisible -or -not $tray.Visible -or (Get-PanelField exiting) -or $script:closedCount) { throw 'X bildirim alanına küçültmedi.' }
    $mouse = [Windows.Forms.MouseEventArgs]::new('Left',1,0,0,0)
    $event = [Windows.Forms.NotifyIcon].GetMethod('OnMouseClick',[Reflection.BindingFlags]'NonPublic,Instance')
    [void]$event.Invoke($tray,@($mouse))
    if (-not $win.IsVisible -or -not (Get-PanelField dirty) -or $ui.SiteName.Text -ne 'Kaydedilmemiş profil' -or -not $ui.SitesTab.IsChecked -or
        -not $ui.Editor.IsVisible -or $ui.Domains.Text -ne 'https://example.org/path' -or -not (Invoke-PanelMethod EditorChanged)) {
        throw 'Simge tıklaması önceki formu geri getirmedi.'
    }
    $tray.ContextMenuStrip.Items[1].PerformClick()
    if (-not $win.IsVisible -or $script:closedCount) { throw 'Taslak onaysız silindi.' }
    Invoke-PanelMethod ReadSettings
    Invoke-TestClick $ui.CancelSite
    $win.Close()
    $tray.ContextMenuStrip.Items[0].PerformClick()
    if (-not $win.IsVisible) { throw 'Menüden geri yükleme çalışmadı.' }
    $win.Close()
    $tray.ContextMenuStrip.Items[1].PerformClick()
    if ($win.IsVisible -or -not (Get-PanelField exiting) -or $script:closedCount -ne 1) { throw 'Panelden çık çalışmadı.' }
} finally { Close-PanelTest }
if ((Get-PanelField tray) -or (Get-Service JosqueDPI).Status -ne $before) { throw 'Simge temizlenmedi veya hizmet durumu değişti.' }
'PASS  X, simge tıklaması, taslak koruma, menüden açma ve hizmeti durdurmadan panelden çıkma'
