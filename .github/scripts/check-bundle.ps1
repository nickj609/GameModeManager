# Every file in bundle/ that runs code (DLLs, .so libraries) against its SHA-256 in bundle/CHECKSUMS.txt, so one that was
# swapped, added or removed shows in review as a changed line of text. -Update writes the list again after a bundled plugin
# was updated on purpose. Runs on Windows PowerShell 5.1 and PowerShell 7.

param([switch]$Update)

$ErrorActionPreference = "Stop"
$bundle = (Resolve-Path (Join-Path $PSScriptRoot "..\..\bundle")).Path.TrimEnd('\', '/')
$list = Join-Path $bundle "CHECKSUMS.txt"

$now = @{}
foreach ($file in Get-ChildItem $bundle -Recurse -File | Where-Object { $_.Extension -in ".dll", ".so", ".exe" }) {
    $now[$file.FullName.Substring($bundle.Length + 1).Replace('\', '/')] = (Get-FileHash $file.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
}

if ($Update) {
    $paths = [string[]]$now.Keys
    [Array]::Sort($paths, [StringComparer]::Ordinal)
    [IO.File]::WriteAllText($list, (($paths | ForEach-Object { "$($now[$_])  $_" }) -join "`n") + "`n")
    "Recorded $($now.Count) files in bundle/CHECKSUMS.txt"
    exit 0
}

$recorded = @{}
foreach ($line in Get-Content $list) {
    if ($line -match '^([0-9a-f]{64})  (.+)$') { $recorded[$Matches[2]] = $Matches[1] }
}
$problems = @()
foreach ($path in $now.Keys) {
    if (-not $recorded.ContainsKey($path)) { $problems += "not recorded: $path" }
    elseif ($recorded[$path] -ne $now[$path]) { $problems += "changed: $path" }
}
foreach ($path in $recorded.Keys) { if (-not $now.ContainsKey($path)) { $problems += "missing: $path" } }
if ($problems.Count -gt 0) {
    $problems | Sort-Object
    "If this was on purpose, run .github/scripts/check-bundle.ps1 -Update and commit bundle/CHECKSUMS.txt."
    exit 1
}
"ok: $($now.Count) bundled files match bundle/CHECKSUMS.txt"
