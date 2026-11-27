[CmdletBinding()]
param(
    [ValidateSet('Debug', 'Release')]
    [string] $Configuration = 'Release',
    [ValidateNotNullOrEmpty()]
    [string] $RuntimeIdentifier = 'win-x64',
    [ValidateNotNullOrEmpty()]
    [string] $InstallPath = (Join-Path $env:ProgramFiles 'Katje\KatjeCompiler')
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$projectPath = Join-Path $PSScriptRoot 'KatjeCompiler\KatjeCompiler.csproj'
if (-not (Test-Path -LiteralPath $projectPath -PathType Leaf)) { throw "KatjeCompiler project was not found at '$projectPath'." }
$InstallPath = [System.IO.Path]::GetFullPath($InstallPath)
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = [Security.Principal.WindowsPrincipal]::new($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host "Administrator permission is required to publish into '$InstallPath'. Requesting elevation..."
    $quotedScript = '"' + $PSCommandPath.Replace('"', '\"') + '"'
    $quotedConfiguration = '"' + $Configuration + '"'
    $quotedRuntime = '"' + $RuntimeIdentifier + '"'
    $quotedInstallPath = '"' + $InstallPath.Replace('"', '\"') + '"'
    $arguments = "-NoProfile -ExecutionPolicy Bypass -File $quotedScript -Configuration $quotedConfiguration -RuntimeIdentifier $quotedRuntime -InstallPath $quotedInstallPath"
    try {
        $elevated = Start-Process -FilePath 'powershell.exe' -ArgumentList $arguments -Verb RunAs -PassThru
        $elevated.WaitForExit()
        $elevated.Refresh()
    }
    catch { throw "Elevation was cancelled or failed. No files were published. $($_.Exception.Message)" }
    if ($elevated.ExitCode -eq 0) { return }
    throw "Elevated KatjeCompiler publish failed with exit code $($elevated.ExitCode)."
}
$logDirectory = Join-Path $PSScriptRoot 'PublishLogs'
New-Item -ItemType Directory -Path $logDirectory -Force | Out-Null
$logPath = Join-Path $logDirectory ("Publish-KatjeCompiler-{0:yyyyMMdd-HHmmss}.log" -f (Get-Date))
Start-Transcript -LiteralPath $logPath -Force | Out-Null
try {
    New-Item -ItemType Directory -Path $InstallPath -Force | Out-Null
    & dotnet publish $projectPath --configuration $Configuration --runtime $RuntimeIdentifier --self-contained true --output $InstallPath
    if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed with exit code $LASTEXITCODE." }
    Write-Host "KatjeCompiler was published successfully to '$InstallPath'."
} catch {
    Write-Error "KatjeCompiler publish failed. $($_.Exception.Message)"
    exit 1
} finally { Stop-Transcript | Out-Null }
