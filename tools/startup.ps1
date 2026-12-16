#Requires -Version 5.1
param([switch]$Remove)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'BlackCatFishCursor.exe'
$folder = [Environment]::GetFolderPath('Startup')
$file = Join-Path $folder 'BlackCatFishCursor.lnk'
if ($Remove) {
    if (Test-Path -LiteralPath $file -PathType Leaf) { Remove-Item -LiteralPath $file }
    Write-Host '已取消开机自启。当前运行的程序可从托盘退出。'
} else {
    if (-not (Test-Path -LiteralPath $exe -PathType Leaf)) { throw '找不到 BlackCatFishCursor.exe' }
    $shell = New-Object -ComObject WScript.Shell
    $link = $shell.CreateShortcut($file)
    $link.TargetPath = $exe
    $link.Arguments = '--startup'
    $link.WorkingDirectory = $root
    $link.IconLocation = $exe + ',0'
    $link.Description = '黑猫小鱼干'
    $link.Save()
    Write-Host '已为当前用户设置登录自启。'
}
