[CmdletBinding()]
param(
    [ValidatePattern('^\d+\.\d+\.\d+(?:-[0-9A-Za-z.-]+)?$')]
    [string]$Version = '1.0.0',
    [switch]$ResetApiKey
)

$ErrorActionPreference = 'Stop'
$solutionPath = Join-Path $PSScriptRoot 'KatjeCompiler.slnx'
$feed = 'https://nuget.katje.org/v3/index.json'
$keyDirectory = Join-Path ([Environment]::GetFolderPath([Environment+SpecialFolder]::ApplicationData)) 'Katje\NuGet'
$keyPath = Join-Path $keyDirectory 'api-key.dpapi'
$packageDirectory = Join-Path $PSScriptRoot "artifacts\nuget\$Version\$([guid]::NewGuid().ToString('N'))"

New-Item -ItemType Directory -Path $keyDirectory -Force | Out-Null

if ($ResetApiKey -or -not (Test-Path -LiteralPath $keyPath -PathType Leaf)) {
    $secureApiKey = Read-Host 'NuGet API key for nuget.katje.org' -AsSecureString
    if ($secureApiKey.Length -eq 0) {
        throw 'The NuGet API key cannot be empty.'
    }

    $encryptedApiKey = ConvertFrom-SecureString -SecureString $secureApiKey
    Set-Content -LiteralPath $keyPath -Value $encryptedApiKey -Encoding ASCII
}
else {
    $encryptedApiKey = (Get-Content -LiteralPath $keyPath -Raw).Trim()
    if ([string]::IsNullOrWhiteSpace($encryptedApiKey)) {
        throw "The stored API key at '$keyPath' is empty. Run this script with -ResetApiKey to replace it."
    }

    $secureApiKey = ConvertTo-SecureString -String $encryptedApiKey
}

$apiKey = [System.Net.NetworkCredential]::new('', $secureApiKey).Password

New-Item -ItemType Directory -Path $packageDirectory -Force | Out-Null

dotnet pack $solutionPath --configuration Release --output $packageDirectory "-p:Version=$Version"
if ($LASTEXITCODE -ne 0) {
    throw "Packing the solution failed with exit code $LASTEXITCODE."
}

$packages = @(Get-ChildItem -Path $packageDirectory -Filter '*.nupkg' -File | Where-Object { $_.Name -notlike '*.symbols.nupkg' })
if ($packages.Count -eq 0) {
    throw "No NuGet packages were produced in '$packageDirectory'."
}

foreach ($package in $packages) {
    Write-Host "Publishing $($package.Name)"
    dotnet nuget push $package.FullName --source $feed --api-key $apiKey --skip-duplicate
    if ($LASTEXITCODE -ne 0) {
        throw "Publishing '$($package.Name)' failed with exit code $LASTEXITCODE."
    }
}

Write-Host "Published $($packages.Count) packages to $feed"
