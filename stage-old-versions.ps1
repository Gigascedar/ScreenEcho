param(
    [Parameter(Mandatory = $true)][string]$CurrentVersion,
    [Parameter(Mandatory = $true)][string]$RollbackVersion,
    [switch]$IncludeLegacy
)

$ErrorActionPreference = 'Stop'
if ($CurrentVersion -notmatch '^\d+\.\d+(?:\.\d+)?$' -or $RollbackVersion -notmatch '^\d+\.\d+(?:\.\d+)?$') {
    throw 'Versions must look like 0.2.5.'
}
if ([version]$CurrentVersion -le [version]$RollbackVersion) {
    throw 'CurrentVersion must be newer than RollbackVersion.'
}

$taskRoot = [IO.Path]::GetFullPath($PSScriptRoot).TrimEnd('\') + '\'
function Get-ReleaseBrand([version]$Version) {
    if ($Version -ge [version]'0.4.4') { return 'ScreenEcho' }
    if ($Version -ge [version]'0.4.0') { return 'ScreenAural' }
    return 'ScreenSound'
}
$taskCurrentBrand = Get-ReleaseBrand $CurrentVersion
$taskRollbackBrand = Get-ReleaseBrand $RollbackVersion
$taskCurrent = Join-Path $taskRoot "release-v$CurrentVersion\$taskCurrentBrand.exe"
$taskRollback = Join-Path $taskRoot "release-v$RollbackVersion\$taskRollbackBrand.exe"
$taskCurrentZip = Join-Path $taskRoot "$taskCurrentBrand-$CurrentVersion-portable.zip"
$taskRollbackZip = Join-Path $taskRoot "$taskRollbackBrand-$RollbackVersion-portable.zip"
foreach ($required in @($taskCurrent, $taskRollback, $taskCurrentZip, $taskRollbackZip)) {
    if (-not (Test-Path -LiteralPath $required -PathType Leaf)) { throw "Required version is missing: $required" }
}

$taskArchive = [IO.Path]::GetFullPath((Join-Path $taskRoot "待手动删除\$CurrentVersion-归档"))
if (-not $taskArchive.StartsWith($taskRoot, [StringComparison]::OrdinalIgnoreCase)) { throw 'Archive outside workspace.' }
$taskRelative = New-Object System.Collections.Generic.List[string]
foreach ($directory in Get-ChildItem -LiteralPath $taskRoot -Directory) {
    if ($directory.Name -match '^release-v(\d+\.\d+(?:\.\d+)?)$' -and [version]$Matches[1] -lt [version]$CurrentVersion -and [version]$Matches[1] -ne [version]$RollbackVersion) {
        $taskRelative.Add($directory.Name)
    }
}
foreach ($file in Get-ChildItem -LiteralPath $taskRoot -File) {
    if ($file.Name -match '^(?:ScreenSound|ScreenAural|ScreenEcho)-(\d+\.\d+(?:\.\d+)?)-portable\.zip$' -and [version]$Matches[1] -lt [version]$CurrentVersion -and [version]$Matches[1] -ne [version]$RollbackVersion) {
        $taskRelative.Add($file.Name)
    }
}
if ($IncludeLegacy) {
    foreach ($item in @(
        'archive', 'dist', 'dist-next', 'release',
        'assets\Liquid.hlsl', 'assets\Liquid.ps',
        'tests\CompileShader.cs', 'tests\CompileShader.exe',
        'tests\LiveAppRouteTest.exe', 'tests\PolicyProbe.exe',
        'tests\ScreenSound.Preview.exe', 'tests\ScreenSound.Preview.exe.config',
        'tests\visual-preview'
    )) { $taskRelative.Add($item) }
}

$taskPlan = New-Object System.Collections.Generic.List[object]
foreach ($relative in $taskRelative) {
    $source = [IO.Path]::GetFullPath((Join-Path $taskRoot $relative))
    $destination = [IO.Path]::GetFullPath((Join-Path $taskArchive $relative))
    if (-not $source.StartsWith($taskRoot, [StringComparison]::OrdinalIgnoreCase) -or
        -not $destination.StartsWith($taskRoot, [StringComparison]::OrdinalIgnoreCase) -or
        $destination.StartsWith($source.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) {
        throw "Unsafe move: $relative"
    }
    if (-not (Test-Path -LiteralPath $source)) { continue }
    if (Test-Path -LiteralPath $destination) { throw "Archive entry already exists: $destination" }
    $taskPlan.Add([pscustomobject]@{ Relative = $relative; Source = $source; Destination = $destination })
}

$taskProcesses = Get-Process | Where-Object { $_.Path }
foreach ($entry in $taskPlan) {
    $sourcePrefix = $entry.Source.TrimEnd('\') + '\'
    if ($taskProcesses | Where-Object {
        $_.Path.Equals($entry.Source, [StringComparison]::OrdinalIgnoreCase) -or
        $_.Path.StartsWith($sourcePrefix, [StringComparison]::OrdinalIgnoreCase)
    }) { throw "A process is using: $($entry.Source)" }
}

New-Item -ItemType Directory -Path $taskArchive -Force | Out-Null
foreach ($entry in $taskPlan) {
    $parent = Split-Path -Parent $entry.Destination
    New-Item -ItemType Directory -Path $parent -Force | Out-Null
    Move-Item -LiteralPath $entry.Source -Destination $entry.Destination
    Write-Output "Staged: $($entry.Relative)"
}
$taskManifest = Join-Path $taskArchive '清单.txt'
$taskHeader = @(
    "ScreenEcho $CurrentVersion 归档；当前版 $CurrentVersion 与回退版 $RollbackVersion 保留在项目根目录。",
    '此文件夹中的路径与项目原路径相同。需要取回时，将文件或文件夹移回项目根目录下的同名位置。',
    '用户配置、恢复记录以及当前构建和测试源码未移动。',
    '',
    '归档内容（相对原项目根目录）：'
)
$taskContents = @(Get-ChildItem -LiteralPath $taskArchive -File -Recurse | Where-Object { $_.FullName -ne $taskManifest } | ForEach-Object { $_.FullName.Substring($taskArchive.Length + 1) })
$taskHeader + $taskContents | Set-Content -LiteralPath $taskManifest -Encoding UTF8
Write-Output "Archive: $taskArchive"
