# Shared by the Workshop addon's scripts: build-menu-images.ps1, build-menu-addon.ps1, render-visuals.ps1 and check-addon.ps1.
# Runs on Windows PowerShell 5.1.

$script:GmmRepo = Split-Path -Parent $PSScriptRoot
$script:AddonImages = Join-Path $env:USERPROFILE "Documents\CS2\addon-images"
$script:AddonStamp = Join-Path $script:AddonImages "addon-build.json"
$script:RenderStamp = Join-Path $script:AddonImages "visuals-render.json"

# The releases the theme is made for, whose menu files the addon packs: the start of each zip's name, and its version.
# MenuManagerCS2 is PanoramaMenuManager. The bundled ones are in README.md's Included table too (check-addon.ps1 compares)
$script:AddonPlugins = [ordered]@{
    "MenuManagerCS2"    = "1.3.01"
    "PMM_GG1MapChooser" = "0.1.0"
    "PMM_SimpleAdmin"   = "0.1.1"
}

# The zip of a plugin's version: 1.3.01 is MenuManagerCS2-1.3.01-cssharp377.zip, not -1.3.010 or -1.3.01.2
function Get-PluginZip([string]$Folder, [string]$Name, [string]$Version) {
    return Get-ChildItem -Path $Folder -Filter "$Name-*.zip" -ErrorAction SilentlyContinue | Sort-Object LastWriteTime -Descending |
        Where-Object { -not $Version -or $_.Name -match "^$([regex]::Escape("$Name-$Version"))(?!\d|\.\d)" } | Select-Object -First 1
}

# One of the server's files: where a server has it, in its csgo folder, or beside the others in a folder of copies
function Get-ServerFile([string]$Folder, [string]$Name) {
    $places = @((Join-Path $Folder $Name))
    if ($Name -like "*.json") { $places = @((Join-Path $Folder "addons\counterstrikesharp\configs\plugins\$([IO.Path]::GetFileNameWithoutExtension($Name))\$Name")) + $places }
    foreach ($path in $places) { if (Test-Path -LiteralPath $path) { return (Resolve-Path -LiteralPath $path).Path } }
    throw "No $Name in $Folder. Copy it there from your server, or pass the server's csgo folder in -ServerFiles."
}

# Every map in gamemodes_server.txt: name -> workshop ID, "" for an official map. The same rule as GameModeManager's MapGroupManager.
function Get-ServerMaps([string]$Folder) {
    $text = [IO.File]::ReadAllText((Get-ServerFile $Folder "gamemodes_server.txt"), [Text.Encoding]::UTF8)
    $maps = [ordered]@{}
    foreach ($block in [regex]::Matches($text, '"maps"\s*\{(.*?)\}', 'Singleline')) {
        foreach ($entry in [regex]::Matches($block.Groups[1].Value, '"([^"]+)"\s*"[^"]*"')) {
            $key = $entry.Groups[1].Value
            if ($key -match '^workshop/(\d+)') { $maps[($key -split '/')[-1]] = $Matches[1] }
            elseif (-not $maps.Contains($key)) { $maps[$key] = "" }
        }
    }
    return $maps
}

# The modes' part of GameModeManager.json, as text: Windows PowerShell's JSON parser rejects this file, though the plugin reads it fine
function Get-ServerModes([string]$Folder) {
    $text = [IO.File]::ReadAllText((Get-ServerFile $Folder "GameModeManager.json"), [Text.Encoding]::UTF8)
    return $text.Substring($text.IndexOf('"MapGroupFile"'))
}

function Get-TextHash([string[]]$Parts) {
    $sha = [Security.Cryptography.SHA256]::Create()
    try { return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes(($Parts -join "`n")))) -replace '-', '' }
    finally { $sha.Dispose() }
}

# Text without its line endings, which Git and a downloaded zip write differently
function Get-FilesHash([string[]]$Files) {
    return Get-TextHash @($Files | ForEach-Object {
        if (-not (Test-Path -LiteralPath $_)) { "missing" }
        elseif ($_ -like "*.png") { (Get-FileHash -LiteralPath $_).Hash }
        else { Get-TextHash @([IO.File]::ReadAllText($_).Replace("`r", "")) }
    })
}

# What the addon is built from. A change to any of these means it needs building and uploading again.
function Get-AddonInputsHash {
    $files = @("addon\menu_theme.css", "addon\vote_footer.css", "addon\admin_theme.css", "tools\build-menu-addon.ps1",
        "bundle\csgo\resource\platform_english.txt", "addon\images\notify_ok.png", "addon\images\notify_warn.png", "addon\images\notify_err.png") | ForEach-Object { Join-Path $script:GmmRepo $_ }
    $versions = @($script:AddonPlugins.Keys | ForEach-Object { "$_-$($script:AddonPlugins[$_])" })
    $pictures = ""
    $manifest = Join-Path $script:AddonImages "images.json"
    if (Test-Path $manifest) {
        $images = [IO.File]::ReadAllText($manifest, [Text.Encoding]::UTF8) | ConvertFrom-Json
        $pictures = (@($images.maps.PSObject.Properties | ForEach-Object { "$($_.Name)=$($_.Value)" }) + @($images.modes.PSObject.Properties | ForEach-Object { "$($_.Name)=$($_.Value)" })) -join ";"
    }
    return Get-TextHash (@((Get-FilesHash $files)) + $versions + @($pictures))
}

# What the screenshots and thumbnail are drawn from
function Get-VisualsInputsHash {
    return Get-FilesHash (@("addon\mockups\scenes.html", "addon\mockups\thumbnail.html", "addon\menu_theme.css", "addon\vote_footer.css", "addon\admin_theme.css") | ForEach-Object { Join-Path $script:GmmRepo $_ })
}

function Write-Stamp([string]$Path, [string]$Hash) {
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $Path) | Out-Null
    $stamp = @{ hash = $Hash; time = [DateTimeOffset]::UtcNow.ToUnixTimeSeconds() } | ConvertTo-Json
    [IO.File]::WriteAllText($Path, $stamp, (New-Object Text.UTF8Encoding($false)))
}

function Read-Stamp([string]$Path) {
    if (-not (Test-Path $Path)) { return $null }
    return [IO.File]::ReadAllText($Path) | ConvertFrom-Json
}
