#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$Destination,
    [Parameter(Mandatory)][string]$DownloadPath
)
$ErrorActionPreference = 'Stop'
$ref = 'b5ae84f2e84087bf160bb0471420200dd2b5d809'
Invoke-WebRequest -Uri "https://codeload.github.com/mono/taglib-sharp/zip/$ref" -OutFile $DownloadPath
if ((Get-FileHash -LiteralPath $DownloadPath -Algorithm SHA256).Hash -ne 'AB6FAB7E22C7423E428F591D7525A38CA283D217A49F9772EB9A29CD682C175D') { throw 'TagLibSharp source checksum mismatch.' }
$upstream = [IO.Compression.ZipFile]::OpenRead($DownloadPath)
$bundle = [IO.Compression.ZipFile]::Open($Destination, 'Create')
try {
    $rootFiles = @('COPYING','AUTHORS','README.md','ChangeLog','NEWS','Directory.Build.props','Directory.Build.targets','taglib-sharp.snk','taglib-sharp.pc.in')
    foreach ($entry in $upstream.Entries) {
        $name = $entry.FullName.Split('/',2)[1]
        if (!$entry.Name -or ($name -notin $rootFiles -and !$name.StartsWith('src/TaglibSharp/'))) { continue }
        if ($name -notmatch '^[A-Za-z0-9._/-]+$' -or $name -match '(^|/)\.\.?(/|$)|\.(wav|mp3|flac|ogg|m4a|jpg|png)$') { throw 'TagLibSharp source contains an unexpected path.' }
        $dest = $bundle.CreateEntry($name,'Optimal').Open()
        $src = $entry.Open()
        try { $src.CopyTo($dest) } finally { $src.Dispose(); $dest.Dispose() }
    }
} finally { $upstream.Dispose(); $bundle.Dispose() }
