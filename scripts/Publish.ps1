#requires -Version 7.0
param(
    [Parameter(Mandatory)][string]$OutputDirectory,
    [string]$Dotnet = 'dotnet',
    [string]$ExpectedTag
)
$ErrorActionPreference = 'Stop'
$output = [IO.Path]::GetFullPath($OutputDirectory)
$root = Split-Path -Parent $PSScriptRoot
if ($output.StartsWith(($root + [IO.Path]::DirectorySeparatorChar), [StringComparison]::OrdinalIgnoreCase) -or $output -eq $root) { throw 'Publish outside the repository.' }
[IO.Directory]::CreateDirectory($output) | Out-Null
if (Get-ChildItem -LiteralPath $output -Force) { throw 'Choose an empty output directory.' }
Set-Location $root
$version = ([xml](Get-Content -Raw Directory.Build.props)).Project.PropertyGroup.Version
$tag = "v$version"
if ($ExpectedTag -and $ExpectedTag -cne $tag) { throw "Release tag must be $tag." }
$stage = Join-Path $output '.stage'
$nuget = @('-p:NuGetAuditMode=all', '-warnaserror:NU1903,NU1904')
& $Dotnet publish src/SenkifyMH.App -r win-x64 --self-contained -c Release -o $stage '-p:RestoreLockedMode=true' @nuget
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
$native = '^(Accessibility|clretwrc|clrgc|clrgcexp|clrjit|coreclr|D3DCompiler_47_cor3|hostfxr|hostpolicy|msquic|netstandard|PenImc_cor3|vcruntime140_cor3|wpfgfx_cor3|DirectWriteForwarder|ReachFramework|WindowsBase|WindowsFormsIntegration|mscorlib|mscorrc)\.dll$'
$managed = '^(System([.][A-Za-z0-9]+)*|Microsoft([.][A-Za-z0-9]+)+|UIAutomation[A-Za-z]+|Presentation[A-Za-z0-9_.-]+|NAudio([.][A-Za-z0-9]+)*|NVorbis|TagLibSharp|SQLitePCLRaw\.(core|provider\.winsqlite3)|WebView2Loader|SenkifyMH(\.Core)?)\.dll$'
$entry = '^SenkifyMH\.(exe|deps\.json|runtimeconfig\.json)$'
$bundle = [Collections.Generic.List[IO.FileInfo]]::new()
$rejected = [Collections.Generic.List[string]]::new()
foreach ($file in Get-ChildItem -LiteralPath $stage -File -Recurse) {
    $relative = [IO.Path]::GetRelativePath($stage, $file.FullName)
    if ($relative -match '^(createdump\.exe|mscord(accore(_amd64_amd64_[0-9.]+)?|bi)\.dll|Microsoft\.Web\.WebView2\.(Core|WinForms|Wpf)\.xml)$') { continue }
    $parts = $relative -split '[\\/]'
    $allowed = ($parts.Count -eq 1 -and ($file.Name -match $native -or $file.Name -match $managed -or $file.Name -match $entry)) -or
        ($relative -match '^runtimes[\\/]win-x64[\\/]native[\\/]WebView2Loader\.dll$') -or
        ($parts.Count -eq 2 -and $parts[0] -match '^[a-z]{2}(-[A-Z]{2,4})?$' -and $file.Name -match '^(Microsoft|Presentation|ReachFramework|System|UIAutomation|Windows)[.A-Za-z0-9_-]*\.resources\.dll$')
    if (!$allowed -or ($file.Attributes -band [IO.FileAttributes]::ReparsePoint)) { $rejected.Add($relative); continue }
    $bundle.Add($file)
}
if ($rejected.Count) { throw ('Unexpected publish files: ' + ($rejected -join ', ')) }
$docs = @('LICENSE','README.md','README.ru.md','THIRD-PARTY-NOTICES.md') + @(
    Get-ChildItem -LiteralPath (Join-Path $root 'docs/licenses') -File -Filter '*.txt' | ForEach-Object { "licenses/$($_.Name)" }
)
foreach ($doc in $docs) {
    $source = if ($doc.StartsWith('licenses/')) { Join-Path $root "docs/$doc" } else { Join-Path $root $doc }
    $destination = Join-Path $stage $doc
    [IO.Directory]::CreateDirectory((Split-Path -Parent $destination)) | Out-Null
    Copy-Item -LiteralPath $source -Destination $destination
    $bundle.Add((Get-Item -LiteralPath $destination))
}
$vendorSource = Join-Path $stage 'licenses/TagLibSharp-2.3.0-source.zip'
& (Join-Path $PSScriptRoot 'Get-TagLibSource.ps1') -Destination $vendorSource -DownloadPath (Join-Path $output '.taglib-upstream.zip')
$bundle.Add((Get-Item -LiteralPath $vendorSource))
$archive = Join-Path $output "SenkifyMH-$tag-win-x64-portable.zip"
$zip = [IO.Compression.ZipFile]::Open($archive, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($file in $bundle | Sort-Object FullName) {
        $relative = [IO.Path]::GetRelativePath($stage, $file.FullName).Replace('\','/')
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $file.FullName, $relative, 'Optimal') | Out-Null
    }
} finally { $zip.Dispose() }
$validation = [IO.Compression.ZipFile]::OpenRead($archive)
try {
    $names = @($validation.Entries.FullName)
    if ($names.Count -ne $bundle.Count -or 'SenkifyMH.exe' -cnotin $names -or 'LICENSE' -cnotin $names) { throw 'Archive validation failed.' }
    if ($names | Where-Object { $_ -match '(^[./\\]|(^|/)(Data|Private)(/|$)|\.\./|\.(sqlite|db|wav|mp3|flac|ogg|m4a|csv)$)' }) { throw 'Unexpected data in archive.' }
} finally { $validation.Dispose() }
$checksum = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
"$checksum  $([IO.Path]::GetFileName($archive))" | Set-Content -LiteralPath (Join-Path $output 'SHA256SUMS.txt') -Encoding ascii
Write-Output $archive
