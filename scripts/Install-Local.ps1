#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Archive,
    [Parameter(Mandatory)][string]$Checksums,
    [switch]$NoShortcut
)
$ErrorActionPreference = 'Stop'
$archivePath = (Resolve-Path -LiteralPath $Archive).Path
$name = [IO.Path]::GetFileName($archivePath)
if ($name -notmatch '^SenkifyMH-v[0-9A-Za-z.-]+-win-x64-portable\.zip$') { throw 'Expected a SenkifyMH x64 portable archive.' }
$hash = (Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash.ToLowerInvariant()
if ((Get-Content -Raw -LiteralPath $Checksums).Trim() -cne "$hash  $name") { throw 'Archive checksum mismatch.' }
$parent = [IO.Path]::GetFullPath((Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs'))
$target = Join-Path $parent 'SenkifyMH'
$staging = Join-Path $parent ("SenkifyMH-install-" + [guid]::NewGuid().ToString('N'))
$backup = Join-Path $parent ("SenkifyMH-previous-" + [guid]::NewGuid().ToString('N'))
foreach ($path in @($target, $staging, $backup)) {
    if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $parent) { throw 'Unexpected installation path.' }
}
$existing = Test-Path -LiteralPath $target
if ($existing) {
    $location = Get-Item -LiteralPath $target -Force
    if (($location.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        !(Test-Path -LiteralPath (Join-Path $target '.senkifymh-managed-install'))) { throw 'Existing directory is not a SenkifyMH managed installation.' }
    if (Get-Process SenkifyMH -ErrorAction SilentlyContinue | Where-Object Path -eq (Join-Path $target 'SenkifyMH.exe')) { throw 'Exit SenkifyMH from the tray before replacing its binaries.' }
}
[IO.Directory]::CreateDirectory($staging) | Out-Null
try {
    $zip = [IO.Compression.ZipFile]::OpenRead($archivePath)
    try {
        $names = [Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
        foreach ($entry in $zip.Entries) {
            $entryName = $entry.FullName
            if ($entryName -match '(^[./\\]|(^|/)(Data|Private)(/|$)|(^|/)\.\.?(/|$)|[\\:]|\.(sqlite|db|wav|mp3|flac|ogg|m4a|csv)$)' -or !$names.Add($entryName)) {
                throw 'Archive has an unsafe or duplicate entry.'
            }
        }
        if (!$names.Contains('SenkifyMH.exe')) { throw 'SenkifyMH.exe is missing from the archive.' }
    } finally { $zip.Dispose() }
    Expand-Archive -LiteralPath $archivePath -DestinationPath $staging
    $name | Set-Content -LiteralPath (Join-Path $staging '.senkifymh-managed-install') -Encoding ascii
    if ($existing) { Move-Item -LiteralPath $target -Destination $backup }
    try { Move-Item -LiteralPath $staging -Destination $target }
    catch {
        if ($existing -and !(Test-Path -LiteralPath $target)) { Move-Item -LiteralPath $backup -Destination $target }
        throw
    }
    $oldExe = Join-Path $parent 'MusicHUD/MusicHUD.exe'
    $runKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run'
    $legacy = [Microsoft.Win32.Registry]::GetValue('HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Run', 'MusicHUD', $null)
    if ($legacy -eq ('"{0}" --background' -f $oldExe)) {
        Set-ItemProperty -LiteralPath $runKey -Name SenkifyMH -Value ('"{0}" --background' -f (Join-Path $target 'SenkifyMH.exe'))
        Remove-ItemProperty -LiteralPath $runKey -Name MusicHUD
    }
    if (!$NoShortcut) {
        $desktop = [Environment]::GetFolderPath('DesktopDirectory')
        $shortcutPath = Join-Path $desktop 'SenkifyMH.lnk'
        $shell = New-Object -ComObject WScript.Shell
        $legacyLink = Join-Path $desktop 'MusicHUD.lnk'
        if ((Test-Path -LiteralPath $legacyLink) -and !(Test-Path -LiteralPath $shortcutPath) -and
            $shell.CreateShortcut($legacyLink).TargetPath -eq $oldExe) {
            Move-Item -LiteralPath $legacyLink -Destination $shortcutPath
        }
        $shortcut = $shell.CreateShortcut($shortcutPath)
        $shortcut.TargetPath = Join-Path $target 'SenkifyMH.exe'
        $shortcut.WorkingDirectory = $target
        $shortcut.Description = 'SenkifyMH offline music player'
        $shortcut.Save()
    }
    Join-Path $target 'SenkifyMH.exe'
} finally {
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
}
