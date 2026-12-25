# Checks the Markdown pages people read (README, CONTRIBUTING, docs/): every table row has as many cells as its header, every
# link to a file in the repository finds it, and every ```json example can be read. A "|" inside a cell has to be written "\|",
# in `code` too: without it GitHub cuts the row there, and the command table shows half a command.
# Run from anywhere:  .github/scripts/check-docs.ps1
# Runs on Windows PowerShell 5.1 and PowerShell 7.

$ErrorActionPreference = "Stop"
$repo = (Resolve-Path ([IO.Path]::Combine($PSScriptRoot, "..", ".."))).Path
$problems = New-Object Collections.Generic.List[string]

function Get-CellCount([string]$row) {
    $inner = $row.Trim() -replace '^\|', '' -replace '(?<!\\)\|$', ''
    return [regex]::Matches($inner, '(?<!\\)\|').Count + 1
}

$pages = @(Get-ChildItem $repo -Filter *.md) + @(Get-ChildItem (Join-Path $repo "docs") -Filter *.md -Recurse)
$tables = 0; $links = 0; $examples = 0
foreach ($page in $pages) {
    $name = $page.FullName.Substring($repo.Length + 1).Replace('\', '/')
    $lines = @([IO.File]::ReadAllLines($page.FullName))
    $fence = $null; $json = $null; $cells = 0
    for ($i = 0; $i -lt $lines.Count; $i++) {
        $line = $lines[$i]
        if ($line -match '^\s*```(\w*)') {
            if ($null -eq $fence) {
                $fence = $Matches[1]
                $json = if ($fence -eq "json") { New-Object Text.StringBuilder } else { $null }
            }
            else {
                if ($null -ne $json) {
                    $examples++
                    try { [void]($json.ToString() | ConvertFrom-Json) }
                    catch { $problems.Add("${name}:$($i + 1): the json example above can't be read: $($_.Exception.Message)") }
                }
                $fence = $null; $json = $null
            }
            continue
        }
        if ($null -ne $fence) {
            if ($null -ne $json) { [void]$json.AppendLine($line) }
            continue
        }

        # A table starts at a header row with a |---| row under it
        if ($line -match '^\s*\|') {
            if ($cells -eq 0 -and $i + 1 -lt $lines.Count -and $lines[$i + 1] -match '^\s*\|[\s:|-]+$') { $cells = Get-CellCount $line; $tables++ }
            elseif ($cells -gt 0 -and (Get-CellCount $line) -ne $cells) { $problems.Add("${name}:$($i + 1): $(Get-CellCount $line) cells, the table has $cells`: $($line.Substring(0, [Math]::Min(90, $line.Length)))") }
        }
        else { $cells = 0 }

        foreach ($link in [regex]::Matches($line, '\]\((?!https?:|mailto:|#)([^)#\s]+(?:\([^)]*\))?[^)#\s]*)')) {
            $target = [Uri]::UnescapeDataString($link.Groups[1].Value)
            # On the wiki a page links to another by its name, without .md
            $found = Join-Path $page.DirectoryName $target
            $links++
            if (-not (Test-Path -LiteralPath $found) -and -not (Test-Path -LiteralPath "$found.md")) { $problems.Add("${name}:$($i + 1): no file for the link $target") }
        }
    }
}

Write-Host "Docs checked: $($pages.Count) pages, $tables tables, $links links to files, $examples json examples"
if ($problems.Count -gt 0) {
    $problems | ForEach-Object { Write-Host "  $_" }
    exit 1
}
Write-Host "All good."
