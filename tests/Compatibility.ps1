#Requires -Version 5.1
[CmdletBinding()]
param()
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$output = Join-Path $root ('.local\kontrol-' + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
[void][IO.Directory]::CreateDirectory($output)
$engine = Get-Service -Name JosqueDPI -ErrorAction SilentlyContinue
$scopes = if ($engine -and $engine.Status -eq 'Running') {
    Write-Host 'Çalışan kurulum ve profilleri sınanıyor. Yönlendirme kesilmeyecek.'
    @('Installed')
} else {
    Write-Host 'Windows ayarları değişmeden önce normal bağlantı, ardından geçici yerel proxy sınanacak.'
    & (Join-Path $root 'Build.ps1')
    @('Baseline','Isolated')
}
Write-Host "Yerel rapor klasörü  $output"
foreach ($scope in $scopes) {
    $title = @{Baseline='Normal bağlantı';Isolated='Geçici yerel proxy';Installed='Kurulu JosqueDPI'}[$scope]
    $report = Join-Path $output "$scope.csv"
    Write-Host "`n$title"
    & (Join-Path $PSHOME 'powershell.exe') -NoProfile -File (Join-Path $PSScriptRoot 'Network.ps1') -Scope $scope -OutputPath $report
    $exit = $LASTEXITCODE
    if (Test-Path -LiteralPath $report) {
        $rows = @(Import-Csv -LiteralPath $report)
        $count = @($rows | Where-Object { $_.TLS -eq 'True' -and $_.Route -eq 'True' }).Count
        Write-Host "$count / $($rows.Count) TLS ve yönlendirme kontrolü başarılı. Son satır doğrudan bağlantı kontrolüdür."
    }
    if ($exit -ne 0) { throw "$title kontrolü tamamlanamadı veya bir hedefe erişilemedi." }
}
Write-Host 'HTTP 403 veya 404, bağlantı kurulduğu halde içerik sağlanmadığını gösterebilir.'
