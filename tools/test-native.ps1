#Requires -Version 5.1
# Test private cursor images and mock the system role writes. No global pointer changes.
param([string]$Comparison)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$exe = Join-Path $PWD.Path ('test-native-' + [guid]::NewGuid().ToString('N') + '.exe')
try {
    & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /target:exe /optimize+ /platform:anycpu /codepage:65001 /warn:4 /warnaserror "/out:$exe" /main:BlackCat.VisiblePointerTests /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll src\*.cs tests\VisiblePointerTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Cursor test build failed' }
    if ($Comparison) { & $exe $Comparison } else { & $exe }
    if ($LASTEXITCODE -ne 0) { throw 'Cursor checks failed' }
} finally {
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
    Pop-Location
}
