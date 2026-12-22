#Requires -Version 5.1
[CmdletBinding()]
param([switch]$English,[switch]$Installed,[switch]$CheckNetwork)
$ErrorActionPreference = 'Stop'
. (Join-Path $PSScriptRoot 'PanelFixture.ps1')
function Assert-Experience([bool]$Value,[string]$Label) { if (!$Value) {throw "FAIL $Label"} }
function Send-FileDrop([string]$Path) {
    $transfer = [Windows.DataObject]::new([Windows.DataFormats]::FileDrop,[string[]]@($Path),$false)
    $event = [Windows.DragEventArgs].GetConstructors($flags)[0].Invoke(@($transfer,[Windows.DragDropKeyStates]::None,
        [Windows.DragDropEffects]::Copy,$win,[Windows.Point]::new(15,20)))
    $event.RoutedEvent = [Windows.DragDrop]::PreviewDropEvent
    $win.RaiseEvent($event)
    Assert-Experience $event.Handled 'File drop'
}
$win.Show()
try {
    [IO.File]::WriteAllText($SettingsFile,[Settings]::NewInstallation($true,$false).ToJson())
    Invoke-PanelMethod ReadSettings
    $win.UpdateLayout()
    $label=if($English){'Connection'}else{'Bağlantı'}
    Assert-Experience ($ui.HomeTab.Content -ceq $label -and !$ui.RobloxRow.IsVisible -and $ui.Discord.IsChecked) 'Home locale'
    if ($English) {
        $xaml=[xml][IO.File]::ReadAllText((Join-Path (Split-Path $PSScriptRoot -Parent) 'Dashboard.xaml'))
        $translate=$assembly.GetType('Locale').GetMethod('T',[Reflection.BindingFlags]'Static,NonPublic')
        foreach($item in $xaml.SelectNodes('//text() | //@Content | //@Text | //@Title | //@ToolTip | //@Header | //@AutomationProperties.Name')) {
            if($item.Value -match '[a-zA-Z]' -and $item.Value -notmatch '^\{' -and $item.Value -notin 'JosqueDPI','Roblox','Discord','DNS') {
                Assert-Experience ($translate.Invoke($null,@($item.Value)) -cne $item.Value) "Untranslated $($item.Value)"
            }
        }
        $setup=$assembly.GetType('Setup',$true).GetConstructors($flags)[0].Invoke(@($false))
        $setupWindow=$setup.GetType().GetField('Window',$flags).GetValue($setup)
        Assert-Experience ($setupWindow.FindName('TermsText').Text -match 'Terms of use' -and $setupWindow.FindName('InstallNow').Content -eq 'Install') 'English install'
        $setupWindow.Close()
    }
    Invoke-TestClick $ui.Discord
    Assert-Experience (!$ui.Check.IsEnabled -and !$ui.Power.IsEnabled -and $ui.Discard.IsVisible) 'Unsaved state'
    Invoke-TestClick $ui.Discard
    Assert-Experience ($ui.Discord.IsChecked -and $ui.Power.IsEnabled -and $ui.GoTest.IsEnabled) 'Discard'
    Invoke-TestClick $ui.Discord
    Invoke-TestClick $ui.Apply
    Assert-Experience (!(Get-PanelField config).Active -and !$ui.Power.IsEnabled -and !$ui.Check.IsEnabled) 'Last profile'
    Invoke-TestClick $ui.AddGlobal
    Assert-Experience ($ui.Catalog.Children.Count -ge 5) 'Catalog'
    Invoke-TestClick $ui.Catalog.Children[1]
    Assert-Experience ($null -eq (Get-PanelField config).Roblox) 'Catalog authorization'
    $script:confirmed=$true
    Invoke-TestClick $ui.Catalog.Children[1]
    Assert-Experience ((Get-PanelField config).Roblox -and $ui.Power.IsEnabled -and !$ui.Check.IsEnabled) 'Add Roblox'
    Invoke-TestClick $ui.RemoveRoblox
    Assert-Experience (!$ui.RobloxRow.IsVisible -and $null -eq (Get-PanelField config).Roblox -and !$ui.Power.IsEnabled) 'Remove Roblox'
    Invoke-TestClick $ui.AddGlobal
    Invoke-TestClick $ui.Catalog.Children[0]
    Assert-Experience ((Get-PanelField config).Discord -and $ui.Power.IsEnabled) 'Restore Discord'
    Invoke-TestClick $ui.AddGlobal
    Invoke-TestClick $ui.Catalog.Children[2]
    Assert-Experience ($ui.SiteName.Text -eq 'Steam' -and $ui.Domains.Text.Contains('store.steampowered.com') -and !(Get-PanelField config).Sites.Length) 'Preview before add'
    Invoke-TestClick $ui.SaveSite
    Assert-Experience ((Get-PanelField config).Sites[0].Name -eq 'Steam') 'Website preset'
    $saved=[Settings]::Parse([IO.File]::ReadAllText($SettingsFile))
    $saved.Sites[0].Enabled=$false
    $saved.Sites[0].Domains=@('store.steampowered.com')
    [IO.File]::WriteAllText($SettingsFile,$saved.ToJson())
    Invoke-PanelMethod ReadSettings
    Invoke-TestClick $ui.AddGlobal
    Invoke-TestClick $ui.Catalog.Children[2]
    Assert-Experience ($ui.Domains.Text -eq 'store.steampowered.com' -and !(Get-PanelField config).Sites[0].Enabled) 'Preview saved addresses'
    Invoke-TestClick $ui.SaveSite
    $restored=(Get-PanelField config).Sites
    Assert-Experience ($restored.Count -eq 1 -and $restored[0].Enabled -and $restored[0].Domains.Count -eq 1) 'Re-enable preset without overwriting edits'
    $win.UpdateLayout()
    'PASS  Home, discard, no-profile state, preset confirmation, Discord, Roblox and Steam'
    $path=Join-Path $testDir 'Test Uygulaması.exe'
    [IO.File]::Copy((Join-Path ([Environment]::SystemDirectory) 'curl.exe'),$path)
    $linkFile=Join-Path $testDir 'Test Kısayolu.lnk'
    $link=(New-Object -ComObject WScript.Shell).CreateShortcut($linkFile)
    $link.TargetPath=$path
    $link.Arguments='--version'
    $link.Save()
    $before=[IO.File]::ReadAllText($SettingsFile)
    Send-FileDrop $linkFile
    Assert-Experience ($ui.Home.IsVisible -and $ui.HomeApps.Items.Count -eq 1 -and $ui.HomeApps.Items[0].Path -eq $path -and !$ui.Editor.IsVisible -and !(Get-PanelField search)) 'Shortcut to Connection'
    Assert-Experience ([IO.File]::ReadAllText($SettingsFile) -ceq $before) 'Saving an app must not change profiles'
    Invoke-TestClick $ui.GoSites
    Send-FileDrop $linkFile
    Assert-Experience ((Get-PanelField selectedPath) -eq $path -and $ui.Editor.IsVisible -and $ui.SiteName.Text -eq 'Test Uygulaması') 'Shortcut in site editor'
    Invoke-TestClick $ui.CancelSite
    Invoke-TestClick $ui.AppsTab
    Send-FileDrop $path
    Assert-Experience ($ui.AppList.Items.Count -eq 1 -and $ui.ExePath.Text -eq $path -and $ui.Launch.IsEnabled) 'EXE to single app'
    Invoke-TestClick $ui.ForgetApp
    Send-FileDrop $linkFile
    Assert-Experience ($ui.AppList.Items.Count -eq 1 -and !([IO.File]::ReadAllText($AppFile).Contains('--version'))) 'Shortcut argument safety'
    $browser=Join-Path $testDir 'brave.exe'
    [IO.File]::Copy($path,$browser)
    Send-FileDrop $browser
    Assert-Experience ($ui.HomeApps.Items.Count -eq 2 -and $ui.Chromium.IsChecked -and $ui.ExePath.Text -eq $browser) 'Brave preset'
    Invoke-TestClick $ui.Chromium
    Invoke-TestClick $ui.HomeTab
    Send-FileDrop $browser.ToUpperInvariant()
    Assert-Experience ($ui.HomeApps.Items.Count -eq 2 -and !$ui.HomeApps.Items[1].Chromium) 'Existing preference and duplicate'
    $reopened=$panelType.GetConstructors($flags)[0].Invoke(@([string]$testDir,[string]$AppFile,$save,$confirm))
    $secondWindow=$panelType.GetField('window',$flags).GetValue($reopened)
    try {
        $secondWindow.ShowActivated=$secondWindow.ShowInTaskbar=$false
        $secondWindow.Opacity=0
        $secondWindow.Show()
        $savedRows=$secondWindow.FindName('HomeApps')
        Assert-Experience ($savedRows.IsVisible -and $savedRows.Items.Count -eq 2 -and $savedRows.Items[1].Label -ceq 'Brave' -and !$savedRows.Items[1].Chromium) 'Saved apps on relaunch'
    } finally { $secondWindow.Close() }
    'PASS  Connection, saved Brave, relaunch, duplicate and routing preferences'
    if ([Environment]::Is64BitProcess -and $env:PROCESSOR_ARCHITECTURE -eq 'AMD64') {
        $appRules=Join-Path $testDir 'applications.json'
        $script:confirmed=$false
        Invoke-TestClick $ui.AutoApps
        Assert-Experience (!$ui.AutoApps.IsChecked -and !(Test-Path $appRules)) 'Declined driver consent'
        $script:confirmed=$true
        Invoke-TestClick $ui.AutoApps
        $savedRules=[IO.File]::ReadAllText($appRules)
        Assert-Experience ($ui.AutoApps.IsChecked -and !$savedRules.Contains('brave.exe') -and ($savedRules|ConvertFrom-Json).Entries.Count -eq 2) 'Approved rules'
        Invoke-TestClick $ui.AppsTab
        $ui.AppList.SelectedIndex=1
        Assert-Experience ($ui.CountryControls.IsVisible -and $ui.CountryList.SelectedIndex -eq 0 -and !$ui.ApplyCountry.IsEnabled) 'Default country off'
        $script:confirmed=$false
        Assert-Experience ($ui.ModeList.SelectedIndex -eq 0 -and !$ui.CountryList.IsVisible) 'Default Normal'
        $ui.ModeList.SelectedIndex=1
        Assert-Experience ($ui.GetProfile.IsVisible -and !$ui.CountryList.IsVisible -and $ui.ApplyCountry.IsEnabled) 'Fast offers profile'
        Invoke-TestClick $ui.ApplyCountry
        Assert-Experience ($ui.ModeList.SelectedIndex -eq 0 -and [IO.File]::ReadAllText($appRules) -ceq $savedRules) 'Decline WireGuard'
        $ui.ModeList.SelectedIndex=2
        Assert-Experience ($ui.CountryList.IsVisible -and !$ui.ApplyCountry.IsEnabled) 'Private requires country'
        $ui.CountryList.SelectedIndex=1
        Invoke-TestClick $ui.ApplyCountry
        Assert-Experience ($ui.CountryList.SelectedIndex -eq 0 -and [IO.File]::ReadAllText($appRules) -ceq $savedRules) 'Decline Tor'
        $script:confirmed=$true
        $ui.ModeList.SelectedIndex=2
        $ui.CountryList.SelectedIndex=1
        Invoke-TestClick $ui.ApplyCountry
        $withCountry=[IO.File]::ReadAllText($appRules)
        Assert-Experience ($script:torConsent -and $ui.CountryList.SelectedIndex -eq 1 -and ($withCountry | ConvertFrom-Json).Countries -match '^(01|10)$') 'Save country on one EXE'
        $ui.AppList.SelectedIndex=0
        Assert-Experience ($ui.CountryList.SelectedIndex -eq 0) 'Second app stays local'
        $ui.AppList.SelectedIndex=1
        $script:failApply=$true
        $ui.CountryList.SelectedIndex=2
        Invoke-TestClick $ui.ApplyCountry
        Assert-Experience ($ui.CountryList.SelectedIndex -eq 1 -and [IO.File]::ReadAllText($appRules) -ceq $withCountry) 'Preserve country on failed change'
        $script:failApply=$false
        $ui.ModeList.SelectedIndex=0
        Invoke-TestClick $ui.ApplyCountry
        Assert-Experience ([IO.File]::ReadAllText($appRules) -ceq $savedRules) 'Turn off country and keep local routing'
        'PASS  Normal, Fast and Private per EXE, consent, default off, failed changes, restore'
        $script:failApply=$true
        Invoke-TestClick $ui.ForgetApp
        Assert-Experience ($ui.AppList.Items.Count -eq 2 -and [IO.File]::ReadAllText($appRules) -ceq $savedRules) 'Driver update refused, app preserved'
        $script:failApply=$false
        Invoke-TestClick $ui.ForgetApp
        Assert-Experience ($ui.AppList.Items.Count -eq 1 -and ([IO.File]::ReadAllText($appRules)|ConvertFrom-Json).Entries.Count -eq 1) 'Remove active app'
        Send-FileDrop $browser
        Assert-Experience ($ui.AppList.Items.Count -eq 2 -and [IO.File]::ReadAllText($appRules) -ceq $savedRules) 'New EXE joins automatic mode'
        Invoke-TestClick $ui.HomeTab
        Invoke-TestClick $ui.AutoApps
        Assert-Experience (!$ui.AutoApps.IsChecked -and !(Test-Path $appRules) -and $ui.HomeApps.Items.Count -eq 2) 'Disable driver, keep saved apps'
        'PASS  WinDivert opt-in, reject, add, remove, recovery, disable (isolated settings)'
        function Click-Connection {
            $ui.HomeApps.UpdateLayout()
            $row=$ui.HomeApps.ItemContainerGenerator.ContainerFromIndex(1)
            Invoke-TestClick (Find-Button $row 'ConnectApp')
        }
        $script:confirmed=$false
        Click-Connection
        Assert-Experience (!(Test-Path $appRules)) 'Declined first connection'
        $script:confirmed=$true
        Click-Connection
        $item=$ui.HomeApps.Items[1]
        Assert-Experience ($script:torConsent -and $item.Country -eq 8 -and $item.Guarded -and !$item.Paused -and
            $ui.HomeApps.Items[0].Paused -and !$ui.HomeApps.Items[0].Country) 'Only selected app uses automatic Tor'
        $connected=[IO.File]::ReadAllText($appRules)
        $timer=Get-PanelField statusTimer
        Assert-Experience $timer.IsEnabled 'Refresh selected mode on visible home page'
        Invoke-TestClick $ui.SettingsTab
        Assert-Experience (!$timer.IsEnabled) 'No refresh on settings'
        Invoke-TestClick $ui.HomeTab
        $win.Hide()
        Assert-Experience (!$timer.IsEnabled) 'No refresh in tray'
        $win.Show()
        Assert-Experience $timer.IsEnabled 'Resume refresh when panel opens'
        $item.Automatic=$true
        $script:confirmed=$false
        Click-Connection
        Assert-Experience ([IO.File]::ReadAllText($appRules) -ceq $connected) 'Refuse pause'
        $script:confirmed=$true
        $item.Automatic=$true
        Click-Connection
        Assert-Experience ($item.Paused -and $item.Guarded -and $item.Country -eq 8) 'Pause keeps settings'
        Assert-Experience (!$timer.IsEnabled) 'No refresh while paused'
        Click-Connection
        Assert-Experience (!$item.Paused -and [IO.File]::ReadAllText($appRules) -ceq $connected) 'Resume selected app'
        Invoke-TestClick $ui.AutoApps
        'PASS  Connect, automatic Tor, extra protection, consent, pause, resume and app isolation'
    }
    $resolve=$panelType.GetMethod('ResolveApplication',[Reflection.BindingFlags]'NonPublic,Static')
    foreach($inputPath in @('notepad.exe','\\example.invalid\app\test.lnk',$SettingsFile)) {
        $blocked=$false
        try {[void]$resolve.Invoke($null,@($inputPath))}catch{$blocked=$_.Exception.GetBaseException() -is [ArgumentException]}
        Assert-Experience $blocked 'Invalid application'
    }
    'PASS  WPF drop events, Unicode paths, shortcut arguments, local EXE and rejection of invalid paths'
    if ($CheckNetwork) {
        $real=[Settings]::Parse([IO.File]::ReadAllText("$env:ProgramData\JosqueDPI\settings.json"))
        if(!$real.Active -or !$real.Discord -or $real.Sites.Count){throw 'This test requires active built-in profiles only.'}
        [IO.File]::WriteAllText($SettingsFile,$real.ToJson())
        Invoke-PanelMethod ReadSettings
        Invoke-TestClick $ui.HomeTab
        Invoke-TestClick $ui.GoTest
        Wait-PanelCondition { !(Get-PanelField checking) }
        $count=$real.CheckHosts().Length + $(if ($real.Discord){2}else{0})
        Assert-Experience ($ui.SaveReport.IsEnabled -and $ui.Result.Text.EndsWith("$count / $count") -and !$ui.FixAndCheck.IsVisible) "Network check $($ui.Result.Text) $($ui.NextStep.Text)"
        Assert-Experience (!$ui.TestDetails.IsExpanded -and (Get-PanelField report).Count -eq $count) 'Details'
        $ui.TestDetails.IsExpanded = $true
        $win.UpdateLayout()
        Wait-PanelCondition { $ui.SaveReport.IsVisible }
        Assert-Experience ($ui.SaveReport.IsVisible -and $ui.TestRows.Children.Count -eq $count) 'Show results'
        "PASS  $($ui.Result.Text) $($ui.VpnStatus.Text)"
        Invoke-TestClick $ui.ComparePaths
        Wait-PanelCondition { !(Get-PanelField checking) }
        $lines=Get-PanelField report
        Assert-Experience ($ui.Result.Text.Contains('JosqueDPI') -and $lines.Count -eq $count -and
            @($lines | Where-Object {$_ -match 'JosqueDPI' -and $_ -match 'Direct|Doğrudan'}).Count -eq $count) 'Separate direct and routed results'
        "PASS  $count comparisons"
    }
} finally {
    Close-PanelTest
    if ($browser -and (Test-Path -LiteralPath $browser) -and (Split-Path $browser -Parent) -eq $testDir) {Remove-Item -LiteralPath $browser}
    if ($path -and (Test-Path -LiteralPath $path) -and (Split-Path $path -Parent) -eq $testDir) {Remove-Item -LiteralPath $path}
}
