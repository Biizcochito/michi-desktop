$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET/Framework64/v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Se necesita .NET Framework 4.8 en Windows.' }
$output = Join-Path $PSScriptRoot 'dist'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$refs = @('PresentationCore', 'PresentationFramework', 'WindowsBase') | ForEach-Object { '/reference:' + (Join-Path $framework "WPF/$_.dll") }
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /utf8output "/out:$output/Michi.exe" /reference:System.Xaml.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll @refs (Join-Path $PSScriptRoot 'src/Michi.cs')
if ($LASTEXITCODE -ne 0) { throw 'No se pudo compilar Michi.' }
Write-Host "Listo: $output/Michi.exe"
