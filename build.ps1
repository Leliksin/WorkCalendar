$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    $compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
}
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'The .NET Framework C# compiler was not found.'
}

$output = Join-Path $root 'build'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$manifest = Join-Path $root 'src\WorkCalendar.manifest'
$icon = Join-Path $root 'assets\WorkCalendar.ico'
$clockPeriods = Join-Path $root 'assets\clock-periods.png'
$executable = Join-Path $output 'WorkCalendar.exe'
$sources = @(Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' -File | ForEach-Object FullName)
& $compiler /nologo /target:winexe /optimize+ /codepage:65001 "/win32manifest:$manifest" "/win32icon:$icon" "/resource:$clockPeriods,ClockPeriods" /r:System.Windows.Forms.dll /r:System.Drawing.dll /r:System.Runtime.Serialization.dll "/out:$executable" @sources
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
Write-Output $executable
