param(
    [string]$Release = 'release-v0.4.4',
    [string]$TestSource = 'RuleScrollSmoke.cs',
    [string]$Output = 'scroll-v044'
)
$ErrorActionPreference = 'Stop'
$taskRoot = Split-Path -Parent $PSScriptRoot
$taskRelease = Join-Path $taskRoot $Release
$taskOutput = Join-Path $PSScriptRoot $Output
New-Item -ItemType Directory -Force -Path $taskOutput | Out-Null
Copy-Item -LiteralPath "$taskRelease\ScreenEcho.exe" -Destination "$taskOutput\ScreenEcho.exe" -Force
Copy-Item -LiteralPath "$taskRelease\ScreenEcho.exe.config" -Destination "$taskOutput\ScreenEcho.Tests.exe.config" -Force
Copy-Item -LiteralPath "$taskRelease\fonts" -Destination $taskOutput -Recurse -Force
$taskCompiler = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$taskWpf = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF"
& $taskCompiler /nologo /target:exe /platform:x64 /codepage:65001 /win32manifest:"$taskRoot\app.manifest" /out:"$taskOutput\ScreenEcho.Tests.exe" /reference:"$taskOutput\ScreenEcho.exe" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:"$taskWpf\PresentationCore.dll" /reference:"$taskWpf\WindowsBase.dll" /reference:"$taskWpf\PresentationFramework.dll" /reference:System.Xaml.dll (Join-Path $PSScriptRoot $TestSource)
if ($LASTEXITCODE -ne 0) { throw 'Test compile failed' }
& "$taskOutput\ScreenEcho.Tests.exe" "$taskOutput\overview.png" "$taskOutput\collapsed.png" "$taskOutput\about.png" "$taskOutput\appearance.png" | Tee-Object -FilePath "$taskOutput\result.txt"
if ($LASTEXITCODE -ne 0) { throw 'UI test failed' }
