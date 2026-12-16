#Requires -Version 5.1
# Offline only. Parse the launchers. Exercise the data helpers on an in-memory key.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
foreach ($file in Get-ChildItem -LiteralPath $root -Filter '*.ps1' -File -Recurse) {
    $bytes = [IO.File]::ReadAllBytes($file.FullName)
    if (($bytes[0..2] -join ',') -ne '239,187,191') { throw "Missing BOM $file" }
    $errors = $null
    $null = [System.Management.Automation.Language.Parser]::ParseFile($file.FullName,[ref]$null,[ref]$errors)
    if ($errors) { throw $errors[0] }
}
$startup = [IO.File]::ReadAllText((Join-Path $root 'tools\startup.ps1'))
foreach ($expected in @('$link.Arguments = ''--startup''','$link.Description = ''黑猫小鱼干''',
        '$link.TargetPath = $exe','$link.WorkingDirectory = $root','$link.IconLocation = $exe + '',0''')) {
    if (!$startup.Contains($expected)) { throw "Shortcut field missing $expected" }
}
. (Join-Path $root 'cursor-pack\cursor-common.ps1')
# Exercise the handshake without opening any named event from the desktop session.
$pause = [pscustomobject]@{ sent = $false }
$ack = [pscustomobject]@{ resetSeen = $false; responds = $true }
$pause | Add-Member ScriptMethod Set { $this.sent = $true }
$ack | Add-Member ScriptMethod Reset { $this.resetSeen = $true }
$ack | Add-Member ScriptMethod WaitOne {
    param($ms)
    if ($ms -ne 1500 -or !$pause.sent -or !$this.resetSeen) { throw 'Invalid pause handshake' }
    return $this.responds
}
Request-BlackCatPause $pause $ack
$pause.sent = $false
Request-BlackCatPause $pause $null
if (!$pause.sent) { throw 'Legacy pause failed' }
$ack.responds = $false
try {
    Request-BlackCatPause $pause $ack
    throw 'Missing timeout refusal'
} catch {
    if ($_.Exception.Message -notlike '黑猫尚未确认还原*') { throw }
}
$BackupFile = Join-Path $PSScriptRoot ('mock-' + [guid]::NewGuid().ToString() + '.json')
$mock = [pscustomobject]@{ fields = @{} }
$mock | Add-Member ScriptMethod GetValueNames { return [string[]]$this.fields.Keys }
$mock | Add-Member ScriptMethod GetValueKind { param($id) $this.fields[$id].kind }
$mock | Add-Member ScriptMethod GetValue { param($id,$fallback,$options) $this.fields[$id].value }
$mock | Add-Member ScriptMethod SetValue {
    param($id,$value,$kind) $this.fields[$id] = @{value=$value;kind=$kind.ToString()}
}
$mock | Add-Member ScriptMethod DeleteValue { param($id,$fail) $this.fields.Remove($id) }
try {
    # Never let the missing-backup test reach any real desktop or registry operations.
    function Suspend-BlackCat { throw 'Unexpected desktop access during missing-backup test' }
    function Update-WindowsCursors { throw 'Unexpected desktop refresh during mock test' }
    try {
        Invoke-CursorChange $false
        throw 'Expected uninstall refusal'
    } catch {
        if ($_.Exception.Message -notlike '未找到原生光标备份*') { throw }
    }
    $mock.SetValue('','初始设置','String')
    $mock.SetValue('Arrow','%SystemRoot%\Cursors\aero_arrow.cur','ExpandString')
    $mock.SetValue('Scheme Source',2,'DWord')
    $mock.SetValue('CursorBaseSize',48,'DWord')
    $mock.SetValue('Wait','','String')
    $files = Get-CursorFileMap
    if ($files.Count -ne 17) { throw 'Incomplete pack' }
    Save-CursorSnapshot (Get-CursorSnapshot $mock)
    Set-CursorSnapshot $mock (Get-DefaultCursors)
    Save-CursorSnapshot (Get-CursorSnapshot $mock)
    if ($mock.fields.Count -ne 20) { throw 'Default roles missing' }
    $data = Read-CursorSnapshot
    if ($data['__default__']['value'] -ne '初始设置') { throw 'Default value lost' }
    Set-CursorSnapshot $mock $data
    if ($mock.fields.Count -ne 5 -or $mock.fields[''].value -ne '初始设置' -or
        $mock.fields['Arrow'].value -ne '%SystemRoot%\Cursors\aero_arrow.cur' -or
        $mock.fields['Arrow'].kind -ne 'ExpandString' -or $mock.fields['Wait'].value -ne '' -or
        $mock.fields['CursorBaseSize'].value -ne 48 -or $mock.fields['Scheme Source'].value -ne 2) {
        throw 'Backup restoration mismatch'
    }
    Complete-CursorRestore
    $archived = $BackupFile + '.restored'
    if ((Test-Path -LiteralPath $BackupFile) -or !(Test-Path -LiteralPath $archived)) {
        throw 'Backup was not retired after restore'
    }
    try {
        Invoke-CursorChange $false
        throw 'Expected second uninstall refusal'
    } catch {
        if ($_.Exception.Message -notlike '未找到原生光标备份*') { throw }
    }
    # After uninstalling, a later reinstall must snapshot the user's newer scheme rather than reusing the retired one.
    $mock.SetValue('','新光标方案','String')
    $mock.SetValue('Arrow','%SystemRoot%\Cursors\aero_arrow_xl.cur','ExpandString')
    Save-CursorSnapshot (Get-CursorSnapshot $mock)
    Set-CursorSnapshot $mock (Get-DefaultCursors)
    $fresh = Read-CursorSnapshot
    if ($fresh['__default__']['value'] -ne '新光标方案' -or
        $fresh['Arrow']['value'] -ne '%SystemRoot%\Cursors\aero_arrow_xl.cur') {
        throw 'Fresh backup after restore mismatch'
    }
    Set-CursorSnapshot $mock $fresh
    Complete-CursorRestore
    if ((Test-Path -LiteralPath $BackupFile) -or !(Test-Path -LiteralPath $archived)) {
        throw 'Second backup retirement failed'
    }
    Write-Host "PowerShell $($PSVersionTable.PSVersion) OK. Syntax, BOM, startup flags, pause acknowledgement, paths, backup and restore passed with a mock key."
} finally {
    if (Test-Path -LiteralPath $BackupFile) { [IO.File]::Delete($BackupFile) }
    if (Test-Path -LiteralPath ($BackupFile + '.restored')) { [IO.File]::Delete($BackupFile + '.restored') }
}
