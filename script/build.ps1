$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $PSScriptRoot
$localDotnet = Join-Path $root 'tools\dotnet\dotnet.exe'
$dotnet = if (Test-Path -LiteralPath $localDotnet) {
    $localDotnet
} else {
    $command = Get-Command dotnet -ErrorAction SilentlyContinue
    if ($null -eq $command) {
        throw 'The .NET 8 SDK is required. Install it from https://dotnet.microsoft.com/download/dotnet/8.0.'
    }

    $command.Source
}
$project = Join-Path $root 'src\AgentQuota.Windows\AgentQuota.Windows.csproj'
$tests = Join-Path $root 'tests\AgentQuota.Tests\AgentQuota.Tests.csproj'
$output = Join-Path $root 'artifacts\AgentQuota-win-x64'

$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_CLI_HOME = Join-Path $root '.dotnet-home'
$env:NUGET_PACKAGES = Join-Path $root '.nuget\packages'
$env:APPDATA = Join-Path $env:DOTNET_CLI_HOME 'AppData\Roaming'
$env:LOCALAPPDATA = Join-Path $env:DOTNET_CLI_HOME 'AppData\Local'

& $dotnet restore $tests --configfile (Join-Path $root 'NuGet.Config')
if ($LASTEXITCODE -ne 0) { throw 'Test restore failed.' }
& $dotnet build $tests -c Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
& $dotnet (Join-Path $root 'tests\AgentQuota.Tests\bin\Release\net8.0-windows\AgentQuota.Tests.dll')
if ($LASTEXITCODE -ne 0) { throw 'Tests failed.' }
& $dotnet restore $project -r win-x64 --configfile (Join-Path $root 'NuGet.Config')
if ($LASTEXITCODE -ne 0) { throw 'Publish restore failed.' }
& $dotnet publish $project -c Release -r win-x64 --self-contained true --no-restore `
    -o $output -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:PublishTrimmed=false -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
