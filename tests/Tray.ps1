#Requires -Version 5.1
[CmdletBinding()]
param([switch]$Installed)
$ErrorActionPreference = 'Stop'
$source = if ($Installed) { Join-Path $env:ProgramFiles 'JosqueDPI' } else { Split-Path $PSScriptRoot -Parent }
$before = (Get-Service JosqueDPI).Status
. (Join-Path $source 'JosqueDPI.ps1')
$win.ShowActivated = $false
$win.ShowInTaskbar = $false
$win.Opacity = 0
$script:closedCount = 0
$win.Add_Closed({ $script:closedCount++ })
try {
    Start-JosqueTray
    $win.Show()
    $ui.GoSites.RaiseEvent([Windows.RoutedEventArgs]::new([Windows.Controls.Button]::ClickEvent))
    $ui.SiteName.Text = 'Kaydedilmemiş profil'
    $ui.Domains.Text = 'https://example.org/path'
    Set-Dirty
    $win.Close()
    if ($win.IsVisible -or -not $script:Tray.Visible -or $script:ExitPanel -or $script:closedCount) { throw 'X bildirim alanına küçültmedi.' }
    $mouse = [Windows.Forms.MouseEventArgs]::new('Left',1,0,0,0)
    $event = [Windows.Forms.NotifyIcon].GetMethod('OnMouseClick',[Reflection.BindingFlags]'NonPublic,Instance')
    [void]$event.Invoke($script:Tray,@($mouse))
    if (-not $win.IsVisible -or -not $script:Dirty -or $ui.SiteName.Text -ne 'Kaydedilmemiş profil' -or -not $ui.SitesTab.IsChecked -or
        -not $ui.Editor.IsVisible -or $ui.Domains.Text -ne 'https://example.org/path' -or -not (Test-EditorChanged)) {
        throw 'Simge tıklaması önceki formu geri getirmedi.'
    }
    $script:Dirty = $false
    Reset-SiteForm
    $win.Close()
    $script:Tray.ContextMenuStrip.Items[0].PerformClick()
    if (-not $win.IsVisible) { throw 'Menüden geri yükleme çalışmadı.' }
    $win.Close()
    $script:Tray.ContextMenuStrip.Items[1].PerformClick()
    if ($win.IsVisible -or -not $script:ExitPanel -or $script:closedCount -ne 1) { throw "Panelden çık çalışmadı. Görünür=$($win.IsVisible) Çıkış=$script:ExitPanel Kapanma=$script:closedCount" }
} finally {
    $script:Dirty = $false
    Reset-SiteForm
    $script:ExitPanel = $true
    Stop-JosqueTray
    if (-not $script:closedCount) { $win.Close() }
}
if ($script:Tray -or (Get-Service JosqueDPI).Status -ne $before) { throw 'Simge temizlenmedi veya hizmet durumu değişti.' }
'PASS  X, simge tıklaması, taslak koruma, menüden açma ve hizmeti durdurmadan panelden çıkma'
