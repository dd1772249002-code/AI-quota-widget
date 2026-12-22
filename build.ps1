$ErrorActionPreference = 'Stop'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler)) { throw '未找到 Windows .NET Framework 编译器。需要启用 .NET Framework 4.x；本脚本不会安装组件。' }
$outputDir = Join-Path $PSScriptRoot 'bin'
New-Item -ItemType Directory -Path $outputDir -Force | Out-Null
$framework = Split-Path $compiler
$outputFile = Join-Path $outputDir 'QuotaWidget.exe'
if (Test-Path -LiteralPath $outputFile) {
    try { $lockCheck = [IO.File]::Open($outputFile, 'Open', 'ReadWrite', 'None'); $lockCheck.Dispose() }
    catch [IO.IOException] { $outputFile = Join-Path $outputDir ('QuotaWidget-next-' + (Get-Date -Format 'yyyyMMddHHmmssfff') + '.exe'); Write-Host 'Existing executable is in use; building a separate copy. No running widget will be terminated.' }
}
& $compiler /nologo /target:winexe /optimize+ "/out:$outputFile" /reference:System.dll /reference:System.Core.dll /reference:System.Security.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "/reference:$framework\System.Net.Http.dll" "/reference:$framework\System.Web.Extensions.dll" (Join-Path $PSScriptRoot 'QuotaWidget.cs') (Join-Path $PSScriptRoot 'Popup.cs') (Join-Path $PSScriptRoot 'Usage.cs') (Join-Path $PSScriptRoot 'OpenAiMark.cs') (Join-Path $PSScriptRoot 'ModernMenu.cs') "/resource:$PSScriptRoot\DeepSeek.png,DeepSeek.png" | ForEach-Object { Write-Host $_ }
if ($LASTEXITCODE -ne 0) { throw "编译失败，退出码 $LASTEXITCODE" }
Write-Host "Built: $outputFile"
Write-Output $outputFile
