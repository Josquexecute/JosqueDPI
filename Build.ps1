#Requires -Version 5.1
[CmdletBinding()]
param([switch]$MaintenanceTests)
$ErrorActionPreference = 'Stop'
$compiler = Join-Path ([System.Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Windows PowerShell 5.1 ve .NET Framework 4.8 gerekiyor.' }
$outDir = Join-Path $PSScriptRoot 'bin'
[void][IO.Directory]::CreateDirectory($outDir)
$exe = Join-Path $outDir 'JosqueDPI.exe'
$icon = Join-Path $PSScriptRoot 'JosqueDPI.ico'
$xaml = Join-Path $PSScriptRoot 'Dashboard.xaml'
$view = Join-Path $outDir 'View.g.cs'
# Windows'un kendi derleyicisiyle XAML adlarını tür güvenli alanlara bağla.
$markup = [xml][IO.File]::ReadAllText($xaml)
$fields = @()
$bindings = @()
foreach ($node in $markup.SelectNodes('//*[@Name]')) {
    $type = $node.LocalName
    $ns = if ($type -in 'Path','Ellipse') { 'Shapes' } else { 'Controls' }
    $name = $node.Name
    $fields += "    internal readonly System.Windows.$ns.$type $name;"
    $bindings += "        $name = (System.Windows.$ns.$type)window.FindName(`"$name`");"
}
[IO.File]::WriteAllLines($view,@('internal sealed class View {') + $fields +
    @('    internal View(System.Windows.Window window) {') + $bindings + @('    }','}'))
$wpf = Join-Path ([Runtime.InteropServices.RuntimeEnvironment]::GetRuntimeDirectory()) 'WPF'
$refs = 'PresentationFramework','WindowsBase','PresentationCore' | ForEach-Object { "/reference:$wpf\$_.dll" }
$refs += '/reference:System.IO.Compression.dll'
$helper = Join-Path $outDir 'JosqueTunnel.exe'
Push-Location (Join-Path $PSScriptRoot 'Fast')
try {
    $go = Join-Path $PSScriptRoot '.local\go\bin\go.exe'
    if (!(Test-Path -LiteralPath $go)) { $go = (Get-Command go.exe -ErrorAction Stop).Source }
    & $go build -mod=readonly -trimpath -buildvcs=false -ldflags '-s -w' -o $helper .
    if ($LASTEXITCODE) { throw 'WireGuard bileşeni derlenemedi.' }
} finally { Pop-Location }
$sourceDirs = 'Engine','Desktop','Administration' | ForEach-Object { Join-Path $PSScriptRoot $_ }
$resources = 'Dashboard.xaml','English.tsv','KULLANIM-KOSULLARI.txt','TERMS.en.txt','LICENSE','windows\publisher.cer' | ForEach-Object {
    "/resource:$(Join-Path $PSScriptRoot $_),$([IO.Path]::GetFileName($_))"
}
$src = @(Get-ChildItem -LiteralPath $sourceDirs -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName)
$resources += "/resource:$helper,JosqueTunnel.exe"
$src += Join-Path $PSScriptRoot 'Program.cs'
$target = @('/target:winexe')
if ($MaintenanceTests) {
    $target = @('/target:exe','/main:Maintenance')
    $src += Join-Path $PSScriptRoot 'tests\Maintenance.cs'
    $src += Join-Path $PSScriptRoot 'tests\Scenarios.cs'
    $exe = Join-Path $outDir 'Maintenance.exe'
}
& $compiler /nologo @target /platform:anycpu /optimize+ /warnaserror+ /utf8output /reference:System.ServiceProcess.dll /reference:System.Web.Extensions.dll /reference:System.Windows.Forms.dll /reference:System.Xaml.dll /reference:System.Drawing.dll /reference:System.Management.dll /reference:System.Security.dll /reference:Microsoft.CSharp.dll @refs @resources "/win32manifest:$PSScriptRoot\App.manifest" "/win32icon:$icon" "/out:$exe" $view @src
if ($LASTEXITCODE -ne 0) { throw 'JosqueDPI derlenemedi.' }
Write-Host "Derlendi  $exe"
if ($MaintenanceTests) {
    & $exe
    if ($LASTEXITCODE -ne 0) { throw 'Bakım testleri başarısız.' }
    $prior = $env:JOSQUE_BRIDGE_TEST
    Push-Location (Join-Path $PSScriptRoot 'Fast')
    try {
        $env:JOSQUE_BRIDGE_TEST = '1'
        & $go test -mod=readonly -count=1 -timeout 30s .
        if ($LASTEXITCODE) { throw 'Yerel WireGuard testi başarısız.' }
    } finally { $env:JOSQUE_BRIDGE_TEST = $prior; Pop-Location }
} else {
    [IO.File]::Copy($exe, (Join-Path $outDir 'JosqueDPI-Setup.exe'), $true)
}
