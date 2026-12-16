#Requires -Version 5.1
param([string]$Out = 'BlackCatFishCursor.exe')
$ErrorActionPreference = 'Stop'
Push-Location (Split-Path -Parent $PSScriptRoot)
$oldTemp = $env:TEMP
$oldTmp = $env:TMP
try {
    $env:TMP = $env:TEMP = $PWD.Path
    & 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe' /nologo /target:winexe /optimize+ /platform:anycpu /codepage:65001 /warn:4 /warnaserror /langversion:5 "/out:$Out" /win32manifest:src\app.manifest /win32icon:assets\app_icon.ico /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll src\*.cs
    if ($LASTEXITCODE -ne 0) { throw '编译失败' }
} finally {
    $env:TEMP = $oldTemp
    $env:TMP = $oldTmp
    Pop-Location
}
