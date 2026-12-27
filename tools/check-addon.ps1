# Lists what's out of date in the Workshop addon, its pictures, the screenshots and the README's bundled versions: one line
# for each, saying what to run, and nothing when all is current. Changes nothing.
#
#   .\check-addon.ps1
#   .\check-addon.ps1 -ServerFiles C:\my-server\csgo      also the server's maps and modes that have no picture yet

[CmdletBinding()]
param(
    # The server's csgo folder, or copies of its files in one folder, as for build-menu-images.ps1
    [string]$ServerFiles,
    [string]$WorkshopId = "3831211166",
    [string]$ZipFolder = (Join-Path $env:USERPROFILE "Downloads")
)

$ErrorActionPreference = "Stop"
. (Join-Path $PSScriptRoot "addon-common.ps1")

# Maps and modes that have no picture yet
$manifestPath = Join-Path $script:AddonImages "images.json"
if (-not (Test-Path $manifestPath)) {
    Write-Output "No pictures have been made on this PC. Run tools\build-menu-images.ps1."
}
elseif ($ServerFiles) {
    $images = [IO.File]::ReadAllText($manifestPath, [Text.Encoding]::UTF8) | ConvertFrom-Json
    $known = @($images.maps.PSObject.Properties.Name) + @($images.modes.PSObject.Properties.Name) + @($images.noPreview)
    $serverMaps = Get-ServerMaps $ServerFiles
    $newMaps = @($serverMaps.Keys | Where-Object { $serverMaps[$_] -and $known -notcontains $_ })
    if ($newMaps.Count -gt 0) {
        Write-Output "$($newMaps.Count) workshop map(s) in gamemodes_server.txt have no picture: $($newMaps -join ', '). Run tools\build-menu-images.ps1, then rebuild the addon."
    }

    $config = [IO.File]::ReadAllText((Get-ServerFile $ServerFiles "PMM_GG1MapChooser.json"), [Text.Encoding]::UTF8) | ConvertFrom-Json
    $entries = @($config.Maps.PSObject.Properties.Name)
    $newModes = @([regex]::Matches((Get-ServerModes $ServerFiles), '"Name":\s*"([^"]+)"') | ForEach-Object { $_.Groups[1].Value } | Where-Object { $entries -notcontains $_ } | Select-Object -Unique)
    if ($newModes.Count -gt 0) {
        Write-Output "$($newModes.Count) mode(s) have no picture: $($newModes -join ', '). Run tools\build-menu-images.ps1, then rebuild the addon."
    }
}

# The addon: built from the current files, and uploaded since
$stamp = Read-Stamp $script:AddonStamp
if (-not $stamp -or $stamp.hash -ne (Get-AddonInputsHash)) {
    Write-Output "The addon's files or plugin versions changed since its last build. Close CS2, run tools\build-menu-addon.ps1, then upload it from Workshop Tools."
}
elseif ($WorkshopId) {
    try {
        $body = @{ itemcount = 1; "publishedfileids[0]" = $WorkshopId }
        $item = (Invoke-RestMethod -Method Post -Uri "https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/" -Body $body -TimeoutSec 30).response.publishedfiledetails[0]
        if ([long]$item.time_updated -lt [long]$stamp.time) {
            Write-Output "The addon was built but hasn't been uploaded since. Upload it from Workshop Tools."
        }
    }
    catch { Write-Output "Couldn't ask Steam when the addon was last uploaded: $($_.Exception.Message)" }
}

# The zips the addon is built from
foreach ($name in $script:AddonPlugins.Keys) {
    if (-not (Get-PluginZip $ZipFolder $name $script:AddonPlugins[$name])) {
        Write-Output "$name-$($script:AddonPlugins[$name])'s zip isn't in $ZipFolder. Download it from its releases page before rebuilding the addon."
    }
}

# Screenshots and thumbnail: drawn from the mockups, which should follow the menu theme
$render = Read-Stamp $script:RenderStamp
if (-not $render -or $render.hash -ne (Get-VisualsInputsHash)) {
    Write-Output "The mockups or menu theme changed since the screenshots were made. Update addon\mockups if the menus look different, run tools\render-visuals.ps1, commit docs\images, and upload the changed images on the Workshop page."
}

# The README lists what the zip carries
$text = [IO.File]::ReadAllText((Join-Path $script:GmmRepo "README.md"), [Text.Encoding]::UTF8)
foreach ($row in @(@("PanoramaMenuManager", "MenuManagerCS2"), @("PMM_GG1MapChooser", "PMM_GG1MapChooser"))) {
    $listed = [regex]::Match($text, "\|\s*\[$($row[0])\]\([^)]*\)\s*\|\s*([^|]+?)\s*\|").Groups[1].Value
    if ($listed -ne $script:AddonPlugins[$row[1]]) {
        Write-Output "README.md says $($row[0]) $listed, but tools\addon-common.ps1 has $($script:AddonPlugins[$row[1]]). Update the one that's behind."
    }
}
