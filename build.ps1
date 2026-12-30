param([string]$OutputDirectory = 'release-v1.0.3')
$ErrorActionPreference = 'Stop'
$taskRoot = $PSScriptRoot
$taskCompiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$taskOutput = Join-Path $taskRoot $OutputDirectory
New-Item -ItemType Directory -Force -Path $taskOutput | Out-Null
$taskWpf = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\WPF"
& $taskCompiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 /win32manifest:"$taskRoot\app.manifest" /win32icon:"$taskRoot\assets\Brand.ico" /out:"$taskOutput\ScreenEcho.exe" /reference:System.dll /reference:System.Core.dll /reference:System.Drawing.dll /reference:System.Windows.Forms.dll /reference:System.Web.Extensions.dll /reference:"$taskWpf\PresentationCore.dll" /reference:"$taskWpf\WindowsBase.dll" /reference:"$taskWpf\PresentationFramework.dll" /reference:System.Xaml.dll "/resource:$taskRoot\assets\Brand.png,Brand.png" "/resource:$taskRoot\assets\Brand.ico,Brand.ico" "/resource:$taskRoot\Theme.xaml,Theme.xaml" "$taskRoot\Native.cs" "$taskRoot\Audio.cs" "$taskRoot\AudioMixer.cs" "$taskRoot\Models.cs" "$taskRoot\App.cs" "$taskRoot\AssemblyInfo.cs" "$taskRoot\Engine.cs" "$taskRoot\VolumePolicy.cs" "$taskRoot\Glass.cs" "$taskRoot\Startup.cs" "$taskRoot\RgbColorBoard.cs" "$taskRoot\Shell.cs" "$taskRoot\AudioWorkbench.cs" "$taskRoot\PolicyWorkspace.cs"
if ($LASTEXITCODE -ne 0) { throw 'Build failed' }
& $taskCompiler /nologo /target:exe /platform:x64 /optimize+ /out:"$taskRoot\tests\DefaultProbe.exe" /reference:System.dll /reference:System.Core.dll "$taskRoot\Audio.cs" "$taskRoot\AudioMixer.cs" "$taskRoot\tests\DefaultProbe.cs"
if ($LASTEXITCODE -ne 0) { throw 'Probe build failed' }
Copy-Item -LiteralPath "$taskRoot\ScreenEcho.exe.config" -Destination "$taskOutput\ScreenEcho.exe.config" -Force
Copy-Item -LiteralPath "$taskRoot\THIRD-PARTY-NOTICES.txt" -Destination "$taskOutput\THIRD-PARTY-NOTICES.txt" -Force
New-Item -ItemType Directory -Force -Path "$taskOutput\fonts" | Out-Null
Copy-Item -LiteralPath "$taskRoot\assets\fonts\Orbitron-Variable.ttf" -Destination "$taskOutput\fonts\Orbitron-Variable.ttf" -Force
Copy-Item -LiteralPath "$taskRoot\assets\fonts\OFL-Orbitron.txt" -Destination "$taskOutput\fonts\OFL-Orbitron.txt" -Force
Write-Output "Built: $taskOutput\ScreenEcho.exe"
