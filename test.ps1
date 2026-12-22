param([switch]$ProbeCodex, [switch]$Persistence)
$ErrorActionPreference = 'Stop'
$exe = & (Join-Path $PSScriptRoot 'build.ps1')
function Invoke-Check([string]$Argument, [int]$Timeout = 60000) {
    $info = New-Object System.Diagnostics.ProcessStartInfo
    $info.FileName = $exe
    $info.Arguments = $Argument
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardOutput = $true
    $info.RedirectStandardError = $true
    $process = [System.Diagnostics.Process]::Start($info)
    $outTask = $process.StandardOutput.ReadToEndAsync()
    $errTask = $process.StandardError.ReadToEndAsync()
    if (!$process.WaitForExit($Timeout)) { $process.Kill(); throw "$Argument 超时" }
    $stdout = $outTask.GetAwaiter().GetResult()
    $stderr = $errTask.GetAwaiter().GetResult()
    Write-Host $stdout
    if ($stderr) { Write-Host $stderr }
    $exitCode = $process.ExitCode
    $process.Dispose()
    if ($exitCode -ne 0) { throw "$Argument 失败，退出码 $exitCode" }
}
Invoke-Check '--self-test'
Invoke-Check '--smoke-test' 15000
Write-Host 'PASS: 演示窗体启动和退出，无账户网络访问。位置和交互仍需人工目视确认。'
if ($ProbeCodex) { Invoke-Check '--probe-codex'; Invoke-Check '--probe-codex-no-path' }

if ($Persistence) { Invoke-Check '--test-persistence' }
