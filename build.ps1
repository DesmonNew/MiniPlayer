param([switch]$Check)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$src = Join-Path $root 'src'
$fw = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$wpf = Join-Path $fw 'WPF'
$winmd = Join-Path $env:WINDIR 'System32\WinMetadata'
$outDir = Join-Path $root 'bin'
New-Item -ItemType Directory -Force -Path $outDir | Out-Null
$outFile = Join-Path $outDir 'Mini Player.exe'
$compiler = Join-Path $fw 'csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '.NET Framework 4.x x64 compiler not found.' }
$refs = @(
    'System.dll','System.Core.dll','System.Drawing.dll','System.Windows.Forms.dll',
    'System.Web.Extensions.dll','System.Numerics.dll','System.Numerics.Vectors.dll','Microsoft.CSharp.dll',
    'System.Runtime.WindowsRuntime.dll','System.Runtime.dll','System.Xaml.dll'
) | ForEach-Object { Join-Path $fw $_ }
$refs += @('PresentationFramework.dll','PresentationCore.dll','WindowsBase.dll','UIAutomationClient.dll','UIAutomationTypes.dll') | ForEach-Object { Join-Path $wpf $_ }
$refs += @(Get-ChildItem -LiteralPath $winmd -Filter '*.winmd' | ForEach-Object FullName)
$resources = @('Overlay.xaml','Expanded.xaml','Settings.xaml','Palette.xaml','Sources.xaml','Effects.dll')
$argv = @('/nologo','/target:winexe','/platform:x64','/optimize+','/debug-','/codepage:65001',"/out:$outFile","/win32icon:$(Join-Path $src 'Player.ico')")
$argv += @($refs | ForEach-Object { "/reference:$_" })
$argv += @($resources | ForEach-Object { "/resource:$(Join-Path $src $_),MiniPlayer.$_" })
$argv += @(Get-ChildItem -LiteralPath $src -Filter '*.cs' | ForEach-Object FullName)
& $compiler @argv
if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $LASTEXITCODE" }
Write-Host "Built: $outFile"
if ($Check) {
    $report = Join-Path $outDir 'BuildCheck.txt'
    $proc = Start-Process -FilePath $outFile -ArgumentList @('--check', ('"' + $report + '"')) -WindowStyle Hidden -PassThru -Wait
    if (Test-Path -LiteralPath $report) { Get-Content -LiteralPath $report }
    if ($proc.ExitCode -ne 0) { throw "Self-test failed: $($proc.ExitCode)" }
}
