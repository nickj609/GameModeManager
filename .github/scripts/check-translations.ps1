# Checks GameModeManager's translations (src/GameModeManager/lang/*.json) against English (en.json).
# CounterStrikeSharp swaps a text's colour tags ({GREEN} ...) and then always runs string.Format on it, so a tag it doesn't
# know, a stray brace or an argument English doesn't pass throws when the text is shown, and the player sees nothing.
# So every file must have English's keys, once each and no others, and each text the same arguments ({0}, {1} ...) as
# English's, with nothing else in braces but CounterStrikeSharp's colour tags. Which colours a language uses is its own.
# tests/GameModeManager.Tests (Lang/TranslationTests.cs) formats every text the way CounterStrikeSharp does, too.
# Run from the repository root:  .github/scripts/check-translations.ps1
# Runs on Windows PowerShell 5.1 and PowerShell 7.

$ErrorActionPreference = "Stop"
$langFolder = [IO.Path]::Combine($PSScriptRoot, "..", "..", "src", "GameModeManager", "lang")

# CounterStrikeSharp's ChatColors (1.0.378): the tags it swaps, in any case
$colours = @("Default", "White", "DarkRed", "Green", "LightYellow", "LightBlue", "Olive", "Lime", "Red", "LightPurple", "Purple",
    "Grey", "Yellow", "Gold", "Silver", "Blue", "DarkBlue", "BlueGrey", "Magenta", "LightRed", "Orange", "Darkred")

# The keys in the file's order (duplicates too, which ConvertFrom-Json would hide), and the texts
function Read-Translations([string]$path) {
    $raw = Get-Content $path -Raw -Encoding UTF8
    $names = @([regex]::Matches($raw, '(?m)^\s*"((?:[^"\\]|\\.)*)"\s*:') | ForEach-Object { $_.Groups[1].Value })
    return [pscustomobject]@{ Names = $names; Texts = ($raw | ConvertFrom-Json) }
}

# The arguments a text uses ({0}, {1,5}, {2:N0}), written like "{0}, {1}"
function Get-Arguments([string]$text) {
    $numbers = @([regex]::Matches($text, '\{(\d+)(?:,-?\d+)?(?::[^{}]*)?\}') | ForEach-Object { [int]$_.Groups[1].Value } | Sort-Object -Unique)
    if ($numbers.Count -eq 0) { return "none" }
    return ($numbers | ForEach-Object { "{$_}" }) -join ", "
}

$problems = @()
function Add-Problem([string]$language, [string]$key, [string]$problem) {
    $script:problems += "{0,-8} {1,-36} {2}" -f $language, $key, $problem
}

$english = Read-Translations (Join-Path $langFolder "en.json")
$files = @(Get-ChildItem $langFolder -Filter *.json | Sort-Object Name)
foreach ($file in $files) {
    $language = $file.BaseName
    try {
        $translations = Read-Translations $file.FullName
    }
    catch {
        Add-Problem $language "" "isn't valid JSON: $($_.Exception.Message)"
        continue
    }

    $names = [System.Collections.Generic.HashSet[string]]::new([string[]]$translations.Names)
    foreach ($key in $english.Names) {
        if (-not $names.Contains($key)) { Add-Problem $language $key "is missing" }
    }

    $seen = [System.Collections.Generic.HashSet[string]]::new()
    foreach ($key in $translations.Names) {
        if (-not $seen.Add($key)) {
            Add-Problem $language $key "is there more than once"
            continue
        }
        if ($english.Names -cnotcontains $key) {
            Add-Problem $language $key "isn't in en.json"
            continue
        }
        $text = $translations.Texts.$key
        if ($text -isnot [string]) {
            Add-Problem $language $key "isn't a text"
            continue
        }

        $expected = Get-Arguments $english.Texts.$key
        $actual = Get-Arguments $text
        if ($actual -ne $expected) {
            Add-Problem $language $key "uses arguments $actual, English $expected"
        }

        foreach ($match in [regex]::Matches($text, '\{([^{}]*)\}')) {
            $inner = $match.Groups[1].Value
            if ($inner -notmatch '^\d+(,-?\d+)?(:[^{}]*)?$' -and $colours -notcontains $inner) {
                Add-Problem $language $key "has {$inner}, which is neither an argument nor one of CounterStrikeSharp's colours"
            }
        }
        $left = [regex]::Replace(($text -replace '\{\{|\}\}', ''), '\{[^{}]*\}', '')
        if ($left -match '[{}]') {
            Add-Problem $language $key "has a { or } that isn't part of a tag"
        }
    }
}

Write-Host "Translations checked: $($english.Names.Count) keys in $($files.Count) languages, against en.json"
if ($problems.Count -gt 0) {
    Write-Host "Translations that don't match English:" -ForegroundColor Red
    $problems | ForEach-Object { Write-Host "  $_" }
    exit 1
}
Write-Host "All match." -ForegroundColor Green
