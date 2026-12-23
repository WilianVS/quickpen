$ErrorActionPreference = 'Stop'

$fw = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$csc = Join-Path $fw 'csc.exe'
$wpf = Join-Path $fw 'WPF'

if (-not (Test-Path -LiteralPath $csc)) {
    throw "csc.exe not found at $csc"
}

$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$src = Join-Path $scriptDir 'QuickPen.cs'
$out = Join-Path $scriptDir 'QuickPen.exe'

& $csc `
    /target:winexe `
    /optimize+ `
    /nologo `
    /out:"$out" `
    /r:"$wpf\PresentationFramework.dll" `
    /r:"$wpf\PresentationCore.dll" `
    /r:"$wpf\WindowsBase.dll" `
    /r:"$fw\System.Xaml.dll" `
    /r:"$fw\System.dll" `
    /r:"$fw\System.Core.dll" `
    "$src"

if ($LASTEXITCODE -ne 0) {
    throw "Compilation failed with exit code $LASTEXITCODE"
}

Write-Output "Build succeeded: $out ($((Get-Item -LiteralPath $out).Length) bytes)"
