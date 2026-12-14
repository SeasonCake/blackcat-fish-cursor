#Requires -Version 5.1
. (Join-Path $PSScriptRoot 'cursor-common.ps1')
Invoke-CursorChange $false
Write-Host '已还原系统光标。若有挂件程序正在运行，它将保持暂停。'
