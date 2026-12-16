#Requires -Version 5.1
# Test private cursor images and mock the system role writes. No global pointer changes.
param([string]$Comparison)
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$exe = Join-Path $PWD.Path ('test-native-' + [guid]::NewGuid().ToString('N') + '.exe')
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
try {
    $env:TMP = $env:TEMP = $PWD.Path
    & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /target:exe /optimize+ /platform:anycpu /codepage:65001 /warn:4 /warnaserror /langversion:5 /win32manifest:src\app.manifest "/out:$exe" /main:BlackCat.VisiblePointerTests /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll src\*.cs tests\VisiblePointerTests.cs tests\ReliabilityTests.cs
    if ($LASTEXITCODE -ne 0) { throw 'Cursor test build failed' }
    if ($Comparison) { & $exe $Comparison } else { & $exe }
    if ($LASTEXITCODE -ne 0) { throw 'Cursor checks failed' }
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    if (Test-Path -LiteralPath $exe) { Remove-Item -LiteralPath $exe }
    Pop-Location
}
