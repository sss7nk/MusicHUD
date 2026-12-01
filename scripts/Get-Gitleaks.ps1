#requires -Version 7.0
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
[IO.Directory]::CreateDirectory($Destination) | Out-Null
$zip = Join-Path $Destination 'gitleaks.zip'
Invoke-WebRequest -Uri 'https://github.com/gitleaks/gitleaks/releases/download/v8.30.1/gitleaks_8.30.1_windows_x64.zip' -OutFile $zip
if ((Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash -ne 'd29144deff3a68aa93ced33dddf84b7fdc26070add4aa0f4513094c8332afc4e') { throw 'Gitleaks ZIP checksum mismatch' }
$expanded = Join-Path $Destination 'bin'
Expand-Archive -LiteralPath $zip -DestinationPath $expanded -Force
Join-Path $expanded 'gitleaks.exe'
