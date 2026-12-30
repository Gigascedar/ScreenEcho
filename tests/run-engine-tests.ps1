param([string]$ReportName='engine-v100.json')
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$taskCompiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$taskWpf = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\WPF'
& $taskCompiler /nologo /target:winexe /platform:x64 /codepage:65001 "/win32manifest:$taskRoot\app.manifest" "/out:$PSScriptRoot\TestPlayer.exe" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll "/reference:$taskWpf\PresentationCore.dll" "/reference:$taskWpf\WindowsBase.dll" "$PSScriptRoot\TestPlayer.cs"
if ($LASTEXITCODE -ne 0) { throw 'Test player build failed' }
Copy-Item -LiteralPath "$PSScriptRoot\TestPlayer.exe" -Destination "$PSScriptRoot\TestPlayer.Added.exe" -Force
& $taskCompiler /nologo /target:exe /platform:x64 /codepage:65001 "/out:$PSScriptRoot\ScreenEcho.Tests.exe" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /reference:System.Xaml.dll "/reference:$taskWpf\PresentationCore.dll" "/reference:$taskWpf\WindowsBase.dll" "/reference:$taskWpf\PresentationFramework.dll" "$taskRoot\Native.cs" "$taskRoot\Audio.cs" "$taskRoot\AudioMixer.cs" "$taskRoot\Models.cs" "$taskRoot\Glass.cs" "$taskRoot\Engine.cs" "$taskRoot\VolumePolicy.cs" "$PSScriptRoot\EngineTests.cs"
if ($LASTEXITCODE -ne 0) { throw 'Engine tests build failed' }
& "$PSScriptRoot\ScreenEcho.Tests.exe" "$PSScriptRoot\$ReportName"
if ($LASTEXITCODE -ne 0) { throw "Engine tests failed; see $ReportName" }
Get-Content -LiteralPath "$PSScriptRoot\$ReportName" -Encoding UTF8
