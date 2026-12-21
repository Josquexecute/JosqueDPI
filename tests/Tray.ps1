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
    $tray = Get-PanelField tray
    $win.Show()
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
