# Builds DeadZone.exe with the C# compiler that ships with Windows (.NET Framework 4.x). No SDK needed.
# A running copy is asked to quit cleanly first (so it restores the taskbar and work area), then restarted.
#   .\build.ps1                 local build, version 0.0.0
#   .\build.ps1 -Version 1.2.0  stamps the exe (the release workflow passes the tag)
param([string]$Version = '0.0.0')
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
Set-Location $PSScriptRoot

$wasRunning = $false
if (Get-Process DeadZone -ErrorAction SilentlyContinue) {
    $wasRunning = $true
    & .\DeadZone.exe --exit
    Wait-Process DeadZone -Timeout 5 -ErrorAction SilentlyContinue
    if (Get-Process DeadZone -ErrorAction SilentlyContinue) { throw "DeadZone is still running; exit it from the tray first" }
}

$numeric = ($Version -replace '^v', '') -replace '[-+].*$', ''
if ($numeric -notmatch '^\d+(\.\d+){0,3}$') { throw "Version '$Version' is not like 1.2.3" }
New-Item -ItemType Directory -Force obj | Out-Null
@"
using System.Reflection;
[assembly: AssemblyTitle("Dead Zone")]
[assembly: AssemblyProduct("Dead Zone")]
[assembly: AssemblyDescription("Hide a strip of a monitor that another monitor overlaps")]
[assembly: AssemblyVersion("$numeric")]
[assembly: AssemblyFileVersion("$numeric")]
[assembly: AssemblyInformationalVersion("$($Version -replace '^v', '')")]
"@ | Set-Content -Encoding UTF8 obj\AssemblyInfo.cs

& $csc /nologo /target:winexe /optimize+ /out:DeadZone.exe /win32manifest:app.manifest `
    /r:System.Windows.Forms.dll /r:System.Drawing.dll src\DeadZone.cs obj\AssemblyInfo.cs
if ($LASTEXITCODE -ne 0) { throw "build failed" }
Write-Host "Built $PSScriptRoot\DeadZone.exe ($numeric)"
if ($wasRunning) { Start-Process .\DeadZone.exe; Write-Host "Restarted DeadZone" }
