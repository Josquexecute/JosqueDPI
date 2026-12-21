#Requires -Version 5.1
[CmdletBinding()]
param([switch]$Setup)
$ErrorActionPreference = 'Stop'
$InstallDir = Join-Path ([Environment]::GetFolderPath('ProgramFiles')) 'JosqueDPI'
$Exe = Join-Path $InstallDir 'JosqueDPI.exe'

if (-not $Setup) {
    Start-Process -FilePath $Exe
    return
}
Add-Type -AssemblyName PresentationFramework
$Manager = Join-Path $PSScriptRoot 'Manage.ps1'
$Ps = Join-Path $PSHOME 'powershell.exe'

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
