param([switch]$Integration)
$ErrorActionPreference = 'Stop'
$executable = Join-Path $PSScriptRoot 'dist/Michi.exe'
if (-not (Test-Path -LiteralPath $executable)) { throw 'Primero ejecuta build.ps1.' }
$artifacts = Join-Path $PSScriptRoot 'artifacts'
$modes = @('--logic-test')
if ($Integration) { $modes += '--self-test' }
foreach ($mode in $modes) {
    $testProcess = Start-Process -FilePath $executable -ArgumentList $mode, ('"' + $artifacts + '"') -WorkingDirectory $PSScriptRoot -PassThru
    if (-not $testProcess.WaitForExit(20000)) { $testProcess.Kill(); throw "La prueba $mode superó 20 segundos." }
    $logName = if ($mode -eq '--logic-test') { 'logic-test.txt' } else { 'self-test.txt' }
    Get-Content -LiteralPath (Join-Path $artifacts $logName)
    if ($testProcess.ExitCode -ne 0) { throw "Falló la prueba $mode (código $($testProcess.ExitCode))." }
}
