#Requires -Version 5.1
# Build a portable archive from a fixed list. Never walk a user's installation.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $root
try {
    if (!(Test-Path -LiteralPath 'BlackCatFishCursor.exe' -PathType Leaf)) { throw 'Run tools\build.ps1 first.' }
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $names = @('BlackCatFishCursor.exe','START-HERE.md','assets/app_icon.ico','assets/sprites/manifest.json',
      '启动黑猫小鱼干.bat','一键恢复指针.bat','安装原生黑猫光标.bat','还原系统光标.bat',
      '开机自启-设置.bat','开机自启-取消.bat','tools/startup.ps1',
      'cursor-pack/cursor-common.ps1','cursor-pack/install.ps1','cursor-pack/uninstall.ps1')
    $roles = @('arrow','help','appstarting','wait','crosshair','ibeam','nwpen','no',
      'sizens','sizewe','sizenwse','sizenesw','sizeall','uparrow','hand','pin','person')
    foreach ($role in $roles) {
        if ($role -in 'appstarting','wait') {
            $names += "cursor-pack/$role.ani"
            foreach ($i in 0..7) { $names += "assets/sprites/$role" + "_$i.png" }
        } else {
            $names += "cursor-pack/$role.cur"
            $names += "assets/sprites/$role.png"
        }
    }
    foreach ($type in 'arrow_click','hand_click','dried_fish','fish_bone') { $names += "assets/sprites/$type.png" }
    $dir = [IO.Directory]::CreateDirectory((Join-Path $root 'dist')).FullName
    $file = Join-Path $dir 'BlackCatFishCursor-Windows.zip'
    $tmp = Join-Path $dir ([guid]::NewGuid().ToString('N') + '.zip')
    $zip = [IO.Compression.ZipFile]::Open($tmp,[IO.Compression.ZipArchiveMode]::Create,[Text.Encoding]::UTF8)
    try {
        foreach ($path in $names) {
            $src = Get-Item -LiteralPath (Join-Path $root $path)
            if ($src.Attributes -band [IO.FileAttributes]::ReparsePoint) { throw "Unexpected link $path" }
            $null = [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip,$src.FullName,"BlackCatFishCursor/$path",[IO.Compression.CompressionLevel]::Optimal)
        }
    } finally { $zip.Dispose() }
    if (Test-Path -LiteralPath $file) { [IO.File]::Replace($tmp,$file,[NullString]::Value) }
    else { [IO.File]::Move($tmp,$file) }
    $digest = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    [IO.File]::WriteAllText((Join-Path $dir 'SHA256SUMS.txt'),"$digest  BlackCatFishCursor-Windows.zip"+[Environment]::NewLine,[Text.Encoding]::ASCII)
    Write-Host "$($names.Count) entries in $file"
    Write-Host $digest
} finally { Pop-Location }
