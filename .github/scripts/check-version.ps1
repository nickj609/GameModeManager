# Fails when GameModeManager.Shared changed since the last release but ModuleVersion in src/GameModeManager/Plugin.cs
# didn't move, or when the version is lower than that release's. The NuGet package takes the plugin's version, and NuGet
# keeps the first upload of a version, so a changed API under an old number would never reach plugins that build on it.
# The last release is GitHub's latest one (gh, with GH_TOKEN), else the highest v* tag. Needs the tags: fetch-depth 0.
#   -Base v2.6.0    Compare with that tag instead
# Runs on Windows PowerShell 5.1 and PowerShell 7.

param([string]$Base)

$ErrorActionPreference = "Stop"
$repo = (Resolve-Path (Join-Path $PSScriptRoot "..\..")).Path
$shared = "src/GameModeManager.Shared"

# "2.7.0-beta.1" -> 2.7.0, for comparing
function ConvertTo-Version([string]$Text) {
    $core = ($Text.TrimStart('v') -split '[-+]', 2)[0]
    $parsed = $null
    if ([version]::TryParse($core, [ref]$parsed)) { return $parsed }
    return $null
}

function Invoke-Git([string[]]$Arguments) {
    # A failing git is an answer here (no tag, say): Windows PowerShell would stop on its message under "Stop"
    $ErrorActionPreference = "Continue"
    $output = & git -C $repo @Arguments 2>$null
    if ($LASTEXITCODE -ne 0) { return $null }
    return $output
}

$pluginCs = Get-Content (Join-Path $repo "src\GameModeManager\Plugin.cs") -Raw
$version = [regex]::Match($pluginCs, 'ModuleVersion => "([^"]+)"').Groups[1].Value
if (-not $version) { throw "No ModuleVersion found in src\GameModeManager\Plugin.cs" }
$now = ConvertTo-Version $version
if (-not $now) { throw "ModuleVersion $version isn't a version (major.minor.patch)" }

# The last release: GitHub's latest (the v1.0.7x tags are older test tags), else the highest version tag
if (-not $Base -and (Get-Command gh -ErrorAction SilentlyContinue)) {
    $ErrorActionPreference = "Continue"
    $Base = & gh release view --json tagName --jq .tagName 2>$null
    if ($LASTEXITCODE -ne 0) { $Base = $null }
    $global:LASTEXITCODE = 0
    $ErrorActionPreference = "Stop"
}
if (-not $Base) {
    $Base = @(Invoke-Git @("tag", "--list", "v*")) | Where-Object { $_ -and (ConvertTo-Version $_) } |
        Sort-Object { ConvertTo-Version $_ } | Select-Object -Last 1
}
if (-not $Base) {
    "ok: no earlier release to compare $version with"
    exit 0
}
if (-not (Invoke-Git @("rev-parse", "--verify", "--quiet", "$Base^{commit}"))) {
    "The tag $Base isn't here. Check out with its tags (actions/checkout with fetch-depth: 0)."
    exit 1
}

$released = ConvertTo-Version $Base
if ($now -lt $released) {
    "ModuleVersion $version is lower than the last release, $Base. Set a higher version in src/GameModeManager/Plugin.cs."
    exit 1
}

$changed = @(Invoke-Git @("diff", "--name-only", $Base, "HEAD", "--", $shared)) | Where-Object { $_ }
if ($changed.Count -gt 0 -and $now -eq $released) {
    "$shared changed since $Base, but ModuleVersion is still $version, so the NuGet package would keep the old API:"
    $changed | ForEach-Object { "  $_" }
    "Set a new version in src/GameModeManager/Plugin.cs: a minor one (2.7.0) when members were added, a major one (3.0.0) when any were removed or changed."
    exit 1
}

if ($changed.Count -gt 0) { "ok: $shared changed since $Base and the version moved to $version" }
else { "ok: $shared hasn't changed since $Base ($version)" }
