# Makes the vote panel's pictures: each workshop map's Steam preview. Each mode shows its default map's picture, or CS2's
# own screenshot for an official map, so modes need no files of their own.
# It reads the server's gamemodes_server.txt, GameModeManager.json and PMM_GG1MapChooser.json, and adds the pictures to the last one.
# Pictures go in a folder outside the repo, listed in images.json, and build-menu-addon.ps1 puts them in the addon.
# Each map also gets a wide copy for the web panel's banners (panel-maps\<map>.wide.jpg, up to 1280x720): copy that folder's
# files into the panel's data\maps folder. The main Steam preview is small (about 555 wide), so with a Steam Web API key
# (https://steamcommunity.com/dev/apikey, in $env:STEAM_WEB_API_KEY) the wide copy comes from the map's first big
# Workshop screenshot instead; without one, from the preview.
#
#   $env:STEAM_WEB_API_KEY = "<your key>"; .\build-menu-images.ps1 -ServerFiles C:\my-server\csgo
# Safe to run again: downloads only what's missing. The map previews belong to their authors, so credit them on the Workshop page.
#
#   .\build-menu-images.ps1 -ServerFiles C:\my-server\csgo               # everything, and adds the pictures to PMM_GG1MapChooser.json
#   .\build-menu-images.ps1 -ServerFiles C:\my-server\csgo -Limit 5      # try a few maps first; the config isn't touched

[CmdletBinding()]
param(
    # The server's csgo folder, or copies of the three files in one folder
    [Parameter(Mandatory)]
    [string]$ServerFiles,
    [int]$Limit = 0,
    [string]$OutDir = (Join-Path $env:USERPROFILE "Documents\CS2\addon-images"),   # Where the build looks (addon-common.ps1)
    [string]$SteamKey = $env:STEAM_WEB_API_KEY
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
. (Join-Path $PSScriptRoot "addon-common.ps1")

$configFile = Get-ServerFile $ServerFiles "PMM_GG1MapChooser.json"
$section = Get-ServerModes $ServerFiles
$mapsDir = Join-Path $OutDir "maps"
$sourceDir = Join-Path $OutDir "steam-previews"
$panelDir = Join-Path $OutDir "panel-maps"
$screenDir = Join-Path $OutDir "steam-screenshots"
New-Item -ItemType Directory -Force -Path $mapsDir, $sourceDir, $panelDir, $screenDir | Out-Null

# Define the picture size: vote rows draw 80x45, but the next map card draws the same picture at about 390 wide
$width = 400
$height = 225

# Define the web panel's banner size: wide enough for a desktop banner without stretching
$wideWidth = 1280
$wideHeight = 720

# Define the official maps CS2 has a screenshot for (BuiltinMaps in PMM_GG1MapChooser)
$officialMaps = @("ar_baggage", "ar_pool_day", "ar_shoots", "ar_shoots_night", "cs_italy", "cs_office", "cs_shelter", "de_ancient", "de_ancient_night", "de_anubis", "de_boulder", "de_cache", "de_debris", "de_dust", "de_dust2", "de_eldorado", "de_fachwerk", "de_inferno", "de_mirage", "de_nuke", "de_overpass", "de_poseidon", "de_train", "de_vertigo")

# Maps the bridge has no picture for, and the CS2 screenshot each one shows. rush_001 is official, and the others are versions of
# an official map whose Steam preview is missing.
$extraOfficialMaps = [ordered]@{
    "rush_001" = "rush_001"
    "de_inferno_prophunt" = "de_inferno"
    "de_mirage_prophunt" = "de_mirage"
    "de_nuke_prophunt" = "de_nuke"
    "de_overpass_prophunt" = "de_overpass"
    "de_vertigo_prophunt" = "de_vertigo"
    "de_mirage45" = "de_mirage"
    "de_train_twyxe" = "de_train"
}

# The same rule as PMM_GG1MapChooser's San(): this makes the file name and its CSS class
function Get-SafeName([string]$name) {
    return (-join ($name.Trim().ToLowerInvariant().ToCharArray() | ForEach-Object { if ($_ -match '[a-z0-9_-]') { $_ } else { '_' } }))
}

# A picture from an older size gets made again
function Test-Current([string]$path) {
    if (-not (Test-Path $path)) { return $false }
    $image = [Drawing.Image]::FromFile($path)
    try { return $image.Width -eq $width -and $image.Height -eq $height }
    finally { $image.Dispose() }
}

function New-Canvas([int]$w = $width, [int]$h = $height) {
    $bitmap = New-Object Drawing.Bitmap $w, $h
    $graphics = [Drawing.Graphics]::FromImage($bitmap)
    $graphics.SmoothingMode = 'AntiAlias'
    $graphics.InterpolationMode = 'HighQualityBicubic'
    $graphics.PixelOffsetMode = 'HighQuality'
    return @($bitmap, $graphics)
}

# Draws a picture over the whole canvas, cropping it instead of stretching it
function Add-Cover($graphics, [string]$path, [int]$canvasWidth = $width, [int]$canvasHeight = $height) {
    $image = [Drawing.Image]::FromFile($path)
    try {
        $scale = [Math]::Max($canvasWidth / $image.Width, $canvasHeight / $image.Height)
        $w = [int][Math]::Ceiling($image.Width * $scale)
        $h = [int][Math]::Ceiling($image.Height * $scale)
        $graphics.DrawImage($image, [int](($canvasWidth - $w) / 2), [int](($canvasHeight - $h) / 2), $w, $h)
    }
    finally { $image.Dispose() }
}

# Maps: key -> workshop ID
$workshop = [ordered]@{}
$serverMaps = Get-ServerMaps $ServerFiles
foreach ($map in $serverMaps.Keys) {
    if ($serverMaps[$map]) { $workshop[$map] = $serverMaps[$map] }
}

$keys = @($workshop.Keys)
if ($Limit -gt 0) { $keys = @($keys | Select-Object -First $Limit) }

# Ask Steam about the maps whose previews are missing, 100 at a time
$missing = @($keys | Where-Object { -not (Test-Path (Join-Path $sourceDir ((Get-SafeName $_) + ".img"))) })
$failed = New-Object System.Collections.ArrayList
for ($start = 0; $start -lt $missing.Count; $start += 100) {
    $batch = @($missing | Select-Object -Skip $start -First 100)
    $body = @{ itemcount = $batch.Count }
    for ($i = 0; $i -lt $batch.Count; $i++) { $body["publishedfileids[$i]"] = $workshop[$batch[$i]] }
    $details = (Invoke-RestMethod -Method Post -Uri "https://api.steampowered.com/ISteamRemoteStorage/GetPublishedFileDetails/v1/" -Body $body -TimeoutSec 60).response.publishedfiledetails
    foreach ($key in $batch) {
        $item = $details | Where-Object { "$($_.publishedfileid)" -eq $workshop[$key] } | Select-Object -First 1
        if (-not $item -or -not $item.preview_url) { [void]$failed.Add($key); continue }
        try {
            Invoke-WebRequest -UseBasicParsing -Uri $item.preview_url -OutFile (Join-Path $sourceDir ((Get-SafeName $key) + ".img")) -TimeoutSec 60
        }
        catch { [void]$failed.Add($key) }
    }
    Write-Host "  previews: $([Math]::Min($start + 100, $missing.Count)) / $($missing.Count)"
}

# With a key: each map's first Workshop screenshot at least 1280 wide, for the panel's wide copy (IPublishedFileService needs
# a key; its answer lists the screenshots the Workshop page shows, with their sizes). Asked only for maps without one yet
if ($SteamKey) {
    $noScreen = @($keys | Where-Object { -not (Test-Path (Join-Path $screenDir ((Get-SafeName $_) + ".img"))) })
    for ($start = 0; $start -lt $noScreen.Count; $start += 100) {
        $batch = @($noScreen | Select-Object -Skip $start -First 100)
        $query = "key=$([Uri]::EscapeDataString($SteamKey))&includeadditionalpreviews=true"
        for ($i = 0; $i -lt $batch.Count; $i++) { $query += "&publishedfileids%5B$i%5D=$($workshop[$batch[$i]])" }
        try { $details = (Invoke-RestMethod -Uri "https://api.steampowered.com/IPublishedFileService/GetDetails/v1/?$query" -TimeoutSec 60).response.publishedfiledetails }
        catch { Write-Warning "Steam didn't list the screenshots: $($_.Exception.Message)"; break }
        foreach ($key in $batch) {
            $item = $details | Where-Object { "$($_.publishedfileid)" -eq $workshop[$key] } | Select-Object -First 1
            $shot = @($item.previews) | Where-Object { $_.preview_type -eq 0 -and $_.url } | Select-Object -First 4
            foreach ($candidate in $shot) {
                $file = Join-Path $screenDir ((Get-SafeName $key) + ".img")
                try {
                    Invoke-WebRequest -UseBasicParsing -Uri $candidate.url -OutFile $file -TimeoutSec 60
                    $image = [Drawing.Image]::FromFile($file); $big = $image.Width -ge $wideWidth; $image.Dispose()
                    if ($big) { break }
                    Remove-Item $file
                }
                catch { if (Test-Path $file) { Remove-Item $file } }
            }
        }
        Write-Host "  screenshots: $([Math]::Min($start + 100, $noScreen.Count)) / $($noScreen.Count)"
    }
}

# Make the map pictures
$made = [ordered]@{}
foreach ($key in $keys) {
    $safe = Get-SafeName $key
    $source = Join-Path $sourceDir "$safe.img"
    $target = Join-Path $mapsDir "$safe.png"
    if (-not (Test-Path $source)) { continue }
    if (-not (Test-Current $target)) {
        try {
            $bitmap, $graphics = New-Canvas
            Add-Cover $graphics $source
            $bitmap.Save($target, [Drawing.Imaging.ImageFormat]::Png)
            $graphics.Dispose(); $bitmap.Dispose()
        }
        catch {
            Write-Warning "Skipped $key`: its preview isn't a usable image"
            [void]$failed.Add($key)
            continue
        }
    }
    $made[$key] = "$safe.png"

    # The panel's wide copy, from the full-size preview (a preview narrower than the banner is left at its own width: the
    # panel shows a small picture sharp over a blurred copy rather than stretched). Named by the map, as the panel looks it up
    $wide = Join-Path $panelDir "$key.wide.jpg"
    $screen = Join-Path $screenDir "$safe.img"
    $from = if (Test-Path $screen) { $screen } else { $source }
    $stale = $false
    if ((Test-Path $wide) -and $from -eq $screen) { $old = [Drawing.Image]::FromFile($wide); $stale = $old.Width -lt $wideWidth; $old.Dispose() }
    if (-not (Test-Path $wide) -or $stale) {
        try {
            $image = [Drawing.Image]::FromFile($from)
            $scale = [Math]::Min(1.0, [Math]::Max([double]$wideWidth / $image.Width, [double]$wideHeight / $image.Height))
            $w = [int][Math]::Min($wideWidth, [Math]::Round($image.Width * $scale)); $h = [int][Math]::Min($wideHeight, [Math]::Round($image.Height * $scale))
            $image.Dispose()
            $bitmap, $graphics = New-Canvas $w $h
            Add-Cover $graphics $from $w $h
            $codec = [Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq "image/jpeg" }
            $quality = New-Object Drawing.Imaging.EncoderParameters 1
            $quality.Param[0] = New-Object Drawing.Imaging.EncoderParameter ([Drawing.Imaging.Encoder]::Quality), 85L
            $bitmap.Save($wide, $codec, $quality)
            $graphics.Dispose(); $bitmap.Dispose()
        }
        catch { Write-Warning "No wide copy of $key`: $($_.Exception.Message)" }
    }
}

# Each mode shows its default map: mode name -> what the bridge's Image setting takes
$cards = [ordered]@{}
$noPicture = New-Object System.Collections.ArrayList
foreach ($mode in [regex]::Matches($section, '"Name":\s*"([^"]+)"[^{}]*?"DefaultMap":\s*"([^"]*)"')) {
    $name = $mode.Groups[1].Value
    $map = $mode.Groups[2].Value
    # A default map can be set by its workshop ID
    $byId = @($workshop.Keys | Where-Object { $workshop[$_] -eq $map }) | Select-Object -First 1
    if ($byId) { $map = $byId }
    if ($made.Contains($map)) { $cards[$name] = "maps/$($made[$map])" }
    elseif ($officialMaps -contains $map.ToLowerInvariant()) { $cards[$name] = "s2r://panorama/images/map_icons/screenshots/360p/$($map.ToLowerInvariant())_png.vtex" }
    elseif ($extraOfficialMaps.Contains($map.ToLowerInvariant())) { $cards[$name] = "s2r://panorama/images/map_icons/screenshots/360p/$($extraOfficialMaps[$map.ToLowerInvariant()])_png.vtex" }
    else { [void]$noPicture.Add("$name ($map)") }
}

# The list build-menu-addon.ps1 reads
$utf8 = New-Object Text.UTF8Encoding($false)
$classes = [ordered]@{}
foreach ($mode in $cards.Keys) { $classes[$mode] = $cards[$mode] }
foreach ($map in $extraOfficialMaps.Keys) { $classes[$map] = "s2r://panorama/images/map_icons/screenshots/360p/$($extraOfficialMaps[$map])_png.vtex" }
$manifest = [ordered]@{ maps = $made; modes = $classes; noPreview = @($keys | Where-Object { -not $made.Contains($_) -and -not $extraOfficialMaps.Contains($_) }) }
[IO.File]::WriteAllText((Join-Path $OutDir "images.json"), ($manifest | ConvertTo-Json -Depth 4), $utf8)

# Tell the bridge which picture each entry has. Entries set by hand are kept.
if ($Limit -eq 0) {
    $text = [IO.File]::ReadAllText($configFile, [Text.Encoding]::UTF8)
    $nl = if ($text.Contains("`r`n")) { "`r`n" } else { "`n" }
    $config = $text | ConvertFrom-Json
    $existing = @($config.Maps.PSObject.Properties.Name)
    $block = ""
    foreach ($key in $made.Keys) {
        if ($existing -notcontains $key) { $block += "    `"$key`": {$nl      `"Title`": `"`",$nl      `"Image`": `"maps/$($made[$key])`",$nl      `"Badge`": `"`"$nl    },$nl" }
    }
    foreach ($mode in $cards.Keys) {
        $name = $mode -replace '"', '\"'
        if ($existing -notcontains $mode) { $block += "    `"$name`": {$nl      `"Title`": `"$name`",$nl      `"Image`": `"$($cards[$mode])`",$nl      `"Badge`": `"Mode`"$nl    },$nl" }
    }
    foreach ($map in $extraOfficialMaps.Keys) {
        if ($existing -notcontains $map) { $block += "    `"$map`": {$nl      `"Title`": `"`",$nl      `"Image`": `"$($classes[$map])`",$nl      `"Badge`": `"`"$nl    },$nl" }
    }
    $anchor = [regex]::Match($text, '"Maps":\s*\{\s*')
    if (-not $anchor.Success) { throw "No Maps section in $configFile" }
    $block = $block.TrimStart()
    if (-not ($existing | Where-Object { $_ })) { $block = $block.TrimEnd().TrimEnd(',') + "$nl  " }   # Nothing after it, so no comma
    $text = $text.Insert($anchor.Index + $anchor.Length, $block)
    $null = $text | ConvertFrom-Json
    [IO.File]::WriteAllText($configFile, $text, $utf8)
    Write-Host "  Added $(([regex]::Matches($block, '"Image"')).Count) picture(s) to PMM_GG1MapChooser.json"
}

$bytes = (Get-ChildItem $mapsDir -Filter *.png | Measure-Object Length -Sum).Sum
Write-Host "[OK] $($made.Count) map picture(s), $($cards.Count) mode(s) using a default map's picture, $([int]($bytes / 1KB)) KB of PNGs in $mapsDir" -ForegroundColor Green
if ($noPicture.Count -gt 0) { Write-Host "Mode's default map has no picture: $($noPicture -join ', ')" -ForegroundColor Yellow }
if ($failed.Count -gt 0) { Write-Host "No preview for: $(@($failed | Select-Object -Unique) -join ', ')" -ForegroundColor Yellow }
