#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Archive,
    [Parameter(Mandatory)][string]$Checksums,
    [switch]$NoShortcut
)
$ErrorActionPreference = 'Stop'
$archivePath = (Resolve-Path -LiteralPath $Archive).Path
$name = [IO.Path]::GetFileName($archivePath)
if ($name -notmatch '^MusicHUD-v[0-9A-Za-z.-]+-win-x64-portable\.zip$') { throw 'Expected a MusicHUD x64 portable archive.' }
$hash = (Get-FileHash -LiteralPath $archivePath -Algorithm SHA256).Hash.ToLowerInvariant()
if ((Get-Content -Raw -LiteralPath $Checksums).Trim() -cne "$hash  $name") { throw 'Archive checksum mismatch.' }
$parent = [IO.Path]::GetFullPath((Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Programs'))
$target = Join-Path $parent 'MusicHUD'
$staging = Join-Path $parent ("MusicHUD-install-" + [guid]::NewGuid().ToString('N'))
$backup = Join-Path $parent ("MusicHUD-previous-" + [guid]::NewGuid().ToString('N'))
foreach ($path in @($target, $staging, $backup)) {
    if ([IO.Path]::GetDirectoryName([IO.Path]::GetFullPath($path)) -ne $parent) { throw 'Unexpected installation path.' }
}
$existing = Test-Path -LiteralPath $target
if ($existing) {
    $location = Get-Item -LiteralPath $target -Force
    if (($location.Attributes -band [IO.FileAttributes]::ReparsePoint) -or
        !(Test-Path -LiteralPath (Join-Path $target '.musichud-managed-install'))) { throw 'Existing directory is not a MusicHUD managed installation.' }
    if (Get-Process MusicHUD -ErrorAction SilentlyContinue | Where-Object Path -eq (Join-Path $target 'MusicHUD.exe')) { throw 'Exit MusicHUD from the tray before replacing its binaries.' }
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
        if (!$names.Contains('MusicHUD.exe')) { throw 'MusicHUD.exe is missing from the archive.' }
    } finally { $zip.Dispose() }
    Expand-Archive -LiteralPath $archivePath -DestinationPath $staging
    $name | Set-Content -LiteralPath (Join-Path $staging '.musichud-managed-install') -Encoding ascii
    if ($existing) { Move-Item -LiteralPath $target -Destination $backup }
    try { Move-Item -LiteralPath $staging -Destination $target }
    catch {
        if ($existing -and !(Test-Path -LiteralPath $target)) { Move-Item -LiteralPath $backup -Destination $target }
        throw
    }
    if (!$NoShortcut) {
        $desktop = [Environment]::GetFolderPath('DesktopDirectory')
        $shortcutPath = Join-Path $desktop 'MusicHUD.lnk'
        $shell = New-Object -ComObject WScript.Shell
        $shortcut = $shell.CreateShortcut($shortcutPath)
        $shortcut.TargetPath = Join-Path $target 'MusicHUD.exe'
        $shortcut.WorkingDirectory = $target
        $shortcut.Description = 'MusicHUD offline music player'
        $shortcut.Save()
    }
    Join-Path $target 'MusicHUD.exe'
} finally {
    if (Test-Path -LiteralPath $staging) { Remove-Item -LiteralPath $staging -Recurse -Force }
}
