$ErrorActionPreference = 'Stop'
$executable = Join-Path $PSScriptRoot 'dist/Michi.exe'
if (-not (Test-Path -LiteralPath $executable)) { throw 'Primero ejecuta build.ps1.' }
$archive = Join-Path $PSScriptRoot 'dist/Michi-desktop-win-x64.zip'
Compress-Archive -LiteralPath $executable, (Join-Path $PSScriptRoot 'README.md'), (Join-Path $PSScriptRoot 'CHANGELOG.md') -DestinationPath $archive -Force
$hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
[System.IO.File]::WriteAllText((Join-Path $PSScriptRoot 'dist/SHA256SUMS.txt'), "$hash  Michi-desktop-win-x64.zip`n", (New-Object System.Text.UTF8Encoding($false)))
Write-Host "Paquete: $archive"
