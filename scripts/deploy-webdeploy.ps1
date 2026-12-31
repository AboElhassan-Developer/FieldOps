<#
.SYNOPSIS
    Publishes the API and deploys it to an IIS site with Web Deploy.

.DESCRIPTION
    Builds a Release version of FieldOps.Api into a temporary folder and synchronizes it to the site
    described by a Web Deploy publish profile (.publishSettings) downloaded from the host.
    The credentials are read from the profile and are never printed. Keep the profile outside the repository.

    Requires Web Deploy (msdeploy.exe), which is installed with Visual Studio or separately from Microsoft.

.EXAMPLE
    ./scripts/deploy-webdeploy.ps1 -ProfilePath "D:\secrets\site.publishSettings"

.EXAMPLE
    ./scripts/deploy-webdeploy.ps1 -ProfilePath "D:\secrets\site.publishSettings" -WhatIf
    Shows what would change on the server without changing anything.
#>
param(
    [Parameter(Mandatory)]
    [string]$ProfilePath,

    [string]$MsDeployPath = "C:\Program Files\IIS\Microsoft Web Deploy V3\msdeploy.exe",

    [switch]$WhatIf
)

$ErrorActionPreference = "Stop"
$project = Join-Path $PSScriptRoot "..\backend\src\FieldOps.Api\FieldOps.Api.csproj"

if (-not (Test-Path $MsDeployPath)) { throw "Web Deploy not found at $MsDeployPath" }

[xml]$xml = Get-Content -LiteralPath $ProfilePath -Raw
$publishProfile = $xml.publishData.publishProfile | Where-Object { $_.publishMethod -eq "MSDeploy" } | Select-Object -First 1
if (-not $publishProfile) { throw "No Web Deploy profile found in $ProfilePath" }

# Build into a temporary folder outside the repository.
$output = Join-Path ([System.IO.Path]::GetTempPath()) "fieldops-publish"
if (Test-Path $output) { Remove-Item $output -Recurse -Force }
dotnet publish $project --configuration Release --output $output --nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed" }

# Sync to the site: files are compared by content (checksum), not timestamp, so only real changes are copied;
# the app is taken offline during the copy so files are not locked;
# files on the server that are not part of the build are removed.
$destination = "contentPath=$($publishProfile.msdeploySite)," +
    "ComputerName=https://$($publishProfile.publishUrl):8172/msdeploy.axd?site=$($publishProfile.msdeploySite)," +
    "UserName=$($publishProfile.userName),Password=$($publishProfile.userPWD),AuthType=Basic"

$arguments = @("-verb:sync", "-source:contentPath=$output", "-dest:$destination", "-enableRule:AppOffline", "-useChecksum", "-retryAttempts:2")
if ($WhatIf) { $arguments += "-whatif" }

& $MsDeployPath @arguments
if ($LASTEXITCODE -ne 0) { throw "Web Deploy failed" }

if ($WhatIf) { Write-Host "Dry run only: nothing was changed on the server." }
else { Write-Host "Deployed to $($publishProfile.destinationAppUrl)" }
