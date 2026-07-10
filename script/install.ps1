param(
    [switch]$SkipBuild
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$buildScript = Join-Path $PSScriptRoot 'build.ps1'
$artifact = Join-Path $root 'artifacts\AgentQuota-win-x64\AgentQuota.exe'
$installDirectory = Join-Path $env:LOCALAPPDATA 'AgentQuotaWindows\app'
$installPath = Join-Path $installDirectory 'AgentQuota.exe'
$desktopShortcut = Join-Path ([Environment]::GetFolderPath('Desktop')) 'AgentQuota.lnk'

if (-not $SkipBuild) {
    & $buildScript
    if ($LASTEXITCODE -ne 0) {
        throw 'AgentQuota build failed.'
    }
}

if (-not (Test-Path -LiteralPath $artifact)) {
    throw "Build artifact not found: $artifact"
}

$running = Get-Process -Name 'AgentQuota' -ErrorAction SilentlyContinue |
    Where-Object { $_.Path -eq $installPath }
foreach ($process in $running) {
    Stop-Process -Id $process.Id -Force
    Wait-Process -Id $process.Id -Timeout 10 -ErrorAction SilentlyContinue
}

for ($attempt = 0; $attempt -lt 20; $attempt++) {
    $remaining = Get-Process -Name 'AgentQuota' -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -eq $installPath }
    if ($null -eq $remaining) {
        break
    }

    Start-Sleep -Milliseconds 500
}

if ($null -ne $remaining) {
    throw 'AgentQuota did not exit. Close it from the tray and run the installer again.'
}

New-Item -ItemType Directory -Path $installDirectory -Force | Out-Null
Start-Sleep -Milliseconds 500
Copy-Item -LiteralPath $artifact -Destination $installPath -Force

$shell = New-Object -ComObject WScript.Shell
if (Test-Path -LiteralPath $desktopShortcut) {
    Remove-Item -LiteralPath $desktopShortcut -Force
}
$shortcut = $shell.CreateShortcut($desktopShortcut)
$shortcut.TargetPath = $installPath
$shortcut.IconLocation = "$installPath,0"
$shortcut.WorkingDirectory = $installDirectory
$shortcut.Description = 'AgentQuota for Windows'
$shortcut.Save()

Start-Process -FilePath $installPath
Write-Host "AgentQuota installed: $installPath"
