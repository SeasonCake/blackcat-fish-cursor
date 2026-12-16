$ErrorActionPreference = 'Stop'
$CursorRoot = $PSScriptRoot
$BackupFile = Join-Path $CursorRoot 'backup-cursors.json'
$Roles = @('Arrow','Help','AppStarting','Wait','Crosshair','IBeam','NWPen','No',
           'SizeNS','SizeWE','SizeNWSE','SizeNESW','SizeAll','UpArrow','Hand','Pin','Person')
$Names = @('__default__','Scheme Source') + $Roles

function Get-CursorFileMap {
    $map = @{}
    foreach ($role in $Roles) {
        $suffix = if ($role -in @('Wait','AppStarting')) { '.ani' } else { '.cur' }
        $path = Join-Path $CursorRoot ($role.ToLowerInvariant() + $suffix)
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "缺少文件 $path" }
        $map[$role] = $path
    }
    return $map
}

function Get-CursorSnapshot($key) {
    $snapshot = @{}
    $existing = $key.GetValueNames()
    foreach ($name in $Names) {
        $id = if ($name -eq '__default__') { '' } else { $name }
        if ($existing -contains $id) {
            $kind = $key.GetValueKind($id).ToString()
            if ($kind -notin @('String','ExpandString','DWord','QWord')) { throw "无法备份值类型 $kind" }
            $snapshot[$name] = @{
                kind = $kind
                value = $key.GetValue($id, $null, [Microsoft.Win32.RegistryValueOptions]::DoNotExpandEnvironmentNames)
            }
        } else {
            $snapshot[$name] = @{kind='Absent'}
        }
    }
    return $snapshot
}

function Read-CursorSnapshot {
    Add-Type -AssemblyName System.Web.Extensions
    $serializer = New-Object System.Web.Script.Serialization.JavaScriptSerializer
    $json = [IO.File]::ReadAllText($BackupFile,[Text.Encoding]::UTF8)
    $snapshot = $serializer.DeserializeObject($json)
    foreach ($name in $Names) {
        $item = $snapshot[$name]
        if (-not $item -or $item['kind'] -notin @('String','ExpandString','DWord','QWord','Absent') -or
           ($item['kind'] -ne 'Absent' -and $null -eq $item['value'])) {
            throw "备份不完整，请保留原文件并检查 $BackupFile"
        }
    }
    return $snapshot
}

function Save-CursorSnapshot($snapshot) {
    if (Test-Path -LiteralPath $BackupFile) {
        # Reinstalling must not overwrite the first pre-theme snapshot.
        $null = Read-CursorSnapshot
        return
    }
    $tmp = $BackupFile + '.new'
    try {
        $json = ConvertTo-Json -InputObject $snapshot -Depth 4
        [IO.File]::WriteAllText($tmp,$json,[Text.Encoding]::UTF8)
        [IO.File]::Move($tmp,$BackupFile)
        $null = Read-CursorSnapshot
    } finally {
        if (Test-Path -LiteralPath $tmp) { [IO.File]::Delete($tmp) }
    }
}

function Complete-CursorRestore {
    if (Test-Path -LiteralPath $BackupFile -PathType Leaf) {
        $archived = $BackupFile + '.restored'
        if (Test-Path -LiteralPath $archived -PathType Leaf) {
            [IO.File]::Replace($BackupFile,$archived,[NullString]::Value)
        } else {
            [IO.File]::Move($BackupFile,$archived)
        }
    }
}

function Set-CursorSnapshot($key,$snapshot) {
    foreach ($name in $Names) {
        $id = if ($name -eq '__default__') { '' } else { $name }
        $item = $snapshot[$name]
        if ($item['kind'] -eq 'Absent') {
            $key.DeleteValue($id,$false)
        } else {
            $kind = [Microsoft.Win32.RegistryValueKind]$item['kind']
            $key.SetValue($id,$item['value'],$kind)
        }
    }
}

function Get-DefaultCursors {
    $defaults = @{'__default__'=@{kind='String';value='Windows Default'}
                  'Scheme Source'=@{kind='DWord';value=2}}
    $files = @('aero_arrow','aero_helpsel','aero_working','aero_busy','','','aero_pen','aero_unavail',
               'aero_ns','aero_ew','aero_nwse','aero_nesw','aero_move','aero_up','aero_link','aero_pin','aero_person')
    for ($i=0; $i -lt $Roles.Count; $i++) {
        $ext = if ($i -in @(2,3)) { '.ani' } else { '.cur' }
        $path = '%SystemRoot%\Cursors\' + $files[$i] + $ext
        if (-not $files[$i] -or -not [IO.File]::Exists([Environment]::ExpandEnvironmentVariables($path))) {
            $path = ''
        }
        $defaults[$Roles[$i]] = @{kind='ExpandString';value=$path}
    }
    return $defaults
}

function Request-BlackCatPause($signal, $ack) {
    if ($null -ne $ack) { [void]$ack.Reset() }
    [void]$signal.Set()
    if ($null -ne $ack -and !$ack.WaitOne(1500)) {
        throw '黑猫尚未确认还原，光标方案未改动。请稍后重试。'
    }
}

function Suspend-BlackCat {
    try {
        $signal = [Threading.EventWaitHandle]::OpenExisting('Local\BlackCatFishCursor.Pause')
    } catch [Threading.WaitHandleCannotBeOpenedException] {
        return
    }
    $ack = $null
    try {
        try {
            $ack = [Threading.EventWaitHandle]::OpenExisting('Local\BlackCatFishCursor.PauseAck')
        } catch [Threading.WaitHandleCannotBeOpenedException] {
            # Older versions have only the pause event.
        }
        Request-BlackCatPause $signal $ack
    } finally {
        if ($null -ne $ack) { $ack.Dispose() }
        $signal.Dispose()
    }
}

function Resume-BlackCat {
    try {
        $signal = [Threading.EventWaitHandle]::OpenExisting('Local\BlackCatFishCursor.Resume')
    } catch [Threading.WaitHandleCannotBeOpenedException] {
        return
    }
    try { [void]$signal.Set() } finally { $signal.Dispose() }
}

function Update-WindowsCursors {
    if (-not ('BlackCatRefresh' -as [type])) {
        Add-Type -TypeDefinition @"
using System;
using System.Runtime.InteropServices;
public static class BlackCatRefresh {
    [DllImport("user32.dll", EntryPoint="SystemParametersInfoW", SetLastError=true)]
    public static extern bool Reload(uint action,uint n,IntPtr p,uint flags);
}
"@
    }
    if (-not [BlackCatRefresh]::Reload(0x0057,0,[IntPtr]::Zero,0)) {
        throw 'Windows 未能刷新光标。请重试还原，或注销后重新登录。'
    }
}

function Invoke-CursorChange([bool]$install) {
    # A copy from a different folder has no authority to overwrite the current scheme.
    if (!$install -and !(Test-Path -LiteralPath $BackupFile -PathType Leaf)) {
        throw '未找到原生光标备份，当前方案未改动。请在安装原生包时使用的文件夹里还原。'
    }
    Suspend-BlackCat
    $key = $null
    try {
        if ($install) {
            $files = Get-CursorFileMap
            $target = @{'__default__'=@{kind='String';value='黑猫 × 小鱼干'}
                         'Scheme Source'=@{kind='DWord';value=1}}
            foreach ($role in $Roles) { $target[$role]=@{kind='String';value=$files[$role]} }
        } else {
            $target = Read-CursorSnapshot
        }
        $key = [Microsoft.Win32.Registry]::CurrentUser.OpenSubKey('Control Panel\Cursors',$true)
        if ($null -eq $key) { throw '无法打开当前用户的光标设置。' }
        $before = Get-CursorSnapshot $key
        if ($install) { Save-CursorSnapshot $before }
        try {
            Set-CursorSnapshot $key $target
            $key.Flush()
            Update-WindowsCursors
        } catch {
            Set-CursorSnapshot $key $before
            throw
        }
        if (!$install) { Complete-CursorRestore }
    } catch {
        Update-WindowsCursors
        throw
    } finally {
        if ($null -ne $key) { $key.Dispose() }
    }
}
