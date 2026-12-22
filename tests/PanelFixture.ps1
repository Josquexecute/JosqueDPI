#Requires -Version 5.1
# Test penceresi yönetici çağrılarını ve kullanıcı verilerini geçici klasöre yönlendirir.
Add-Type -AssemblyName PresentationFramework,PresentationCore,WindowsBase,System.Windows.Forms
$syncBefore = [Threading.SynchronizationContext]::Current
[Threading.SynchronizationContext]::SetSynchronizationContext([Windows.Threading.DispatcherSynchronizationContext]::new())
$testDir = Join-Path (Split-Path $PSScriptRoot -Parent) ('.local\panel-' + [guid]::NewGuid().ToString('N'))
[void][IO.Directory]::CreateDirectory($testDir)
$SettingsFile = Join-Path $testDir 'settings.json'
$AppFile = Join-Path $testDir 'apps.json'
[IO.File]::WriteAllText($SettingsFile,'{"Discord":true,"Roblox":true,"Active":false,"Mode":"auto","Sites":[]}')
$exe = if ($Installed) { Join-Path $env:ProgramFiles 'JosqueDPI\JosqueDPI.exe' } else { Join-Path (Split-Path $PSScriptRoot -Parent) 'bin\JosqueDPI.exe' }
$assembly = [Reflection.Assembly]::LoadFrom($exe)
$panelType = $assembly.GetType('Dashboard',$true)
$assembly.GetType('Locale',$true).GetField('English',[Reflection.BindingFlags]'NonPublic,Static').SetValue($null,[bool]$English)
$flags = [Reflection.BindingFlags]'NonPublic,Public,Instance'
$script:confirmed = $script:failApply = $false
$save = [Func[string,Threading.Tasks.Task[bool]]]{
    param($options)
    if ($options -match '^-Action AutoApps -Expected (none|[A-F0-9]{64}) -Applications (\S+) -AcceptDriver( -AcceptTor)?$'){
        $script:torConsent=$options.EndsWith(' -AcceptTor')
        $file=Join-Path $testDir 'applications.json'
        $expected=if(Test-Path -LiteralPath $file){ (Get-FileHash -LiteralPath $file).Hash }else{'none'}
        if($expected -cne $Matches[1]){throw 'Eski uygulama listesi.'}
        if(!$script:failApply){
            if($Matches[2] -eq 'off'){ Remove-Item -LiteralPath $file }
            else{ [IO.File]::WriteAllBytes($file,[Convert]::FromBase64String($Matches[2])) }
        }
        return [Threading.Tasks.Task]::FromResult((-not $script:failApply))
    }
    $hash = (Get-FileHash -LiteralPath $SettingsFile).Hash
    if ($options -notmatch "^-Action Apply -Expected $hash -Configuration (\S+)$") { throw 'Beklenmeyen yönetici çağrısı.' }
    if (-not $script:failApply) { [IO.File]::WriteAllBytes($SettingsFile,[Convert]::FromBase64String($Matches[1])) }
    return [Threading.Tasks.Task]::FromResult((-not $script:failApply))
}
$confirm = [Func[string,bool]]{ return $script:confirmed }
$panel = $panelType.GetConstructors($flags)[0].Invoke(@([string]$testDir,[string]$AppFile,$save,$confirm))
function Get-PanelField([string]$Name) { $panelType.GetField($Name,$flags).GetValue($panel) }
function Invoke-PanelMethod([string]$Name, [object[]]$Params = @()) {
    $panelType.GetMethod($Name,$flags).Invoke($panel,$Params)
}
function Wait-PanelCondition([scriptblock]$Done) {
    $timer=[Diagnostics.Stopwatch]::StartNew()
    do {
        [void]$win.Dispatcher.Invoke([action]{},'ApplicationIdle')
        if (& $Done) { return }
        Start-Sleep -Milliseconds 30
    } while ($timer.Elapsed.TotalSeconds -lt 12)
    throw "Süre doldu: $Done"
}
function Invoke-TestClick($Control) {
    if (-not $Control -or -not $Control.IsEnabled) { throw 'Düğme kullanılamıyor.' }
    $Control.GetType().GetMethod('OnClick',$flags).Invoke($Control,@())
}
function Close-PanelTest {
    $script:confirmed = $true
    Invoke-PanelMethod StopTray
    if (-not (Get-PanelField closed)) { $win.Close() }
    [Threading.SynchronizationContext]::SetSynchronizationContext($syncBefore)
}
$win = Get-PanelField window
$win.ShowActivated = $win.ShowInTaskbar = $false
$win.Opacity = 0
$ui = @{}
$view = Get-PanelField ui
foreach ($field in $view.GetType().GetFields($flags)) { $ui[$field.Name] = $field.GetValue($view) }

function Find-Button($Node,[string]$Tag) {
    if ($Node -is [Windows.Controls.Primitives.ButtonBase] -and (!$Tag -or $Node.Tag -eq $Tag)) { return $Node }
    for ($i=0; $i -lt [Windows.Media.VisualTreeHelper]::GetChildrenCount($Node); $i++) {
        $found = Find-Button ([Windows.Media.VisualTreeHelper]::GetChild($Node,$i)) $Tag
        if ($found) { return $found }
    }
}
