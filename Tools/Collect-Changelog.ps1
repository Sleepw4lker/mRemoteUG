#Requires -Version 7.6

<#
.SYNOPSIS
    Moves the changelog fragments in changelog.d into the Unreleased section of CHANGELOG.TXT.

.DESCRIPTION
    A PR records its user-visible change as a fragment, changelog.d/<name>.<section>.txt, instead
    of editing CHANGELOG.TXT, so two open PRs never change the same file (ADR-0055). Before a
    release is tagged, this script puts every fragment's text under its section of the
    "Unreleased:" block at the top of CHANGELOG.TXT and deletes the fragment.

    <section> is one of security, added, changed, removed, fixed; the sections appear in that
    order. A section the block lacks is created, with its underline, in its place in that order.
    Fragments go at the end of their section, ordered by file name. An "Unreleased:" block is
    started at the top when the first block is a released version.

    A fragment holds one or more entries in the changelog's own style: an entry's first line
    starts in the first column, its continuation lines are indented by two spaces. Leading and
    trailing blank lines are dropped.

    CHANGELOG.TXT keeps the line endings it has. Nothing is committed; review the result with
    git diff and commit it with the release.

.EXAMPLE
    pwsh Tools/Collect-Changelog.ps1 -WhatIf

    Shows which fragments would be collected, and changes nothing.

.EXAMPLE
    pwsh Tools/Collect-Changelog.ps1

    Collects the fragments into CHANGELOG.TXT and deletes them.
#>

[CmdletBinding(SupportsShouldProcess)]
[OutputType([string])]
param (
    # The repository root: the folder holding CHANGELOG.TXT and changelog.d.
    [ValidateScript({ Test-Path -LiteralPath $_ -PathType Container })]
    [string] $Root = (Split-Path -Path $PSScriptRoot -Parent)
)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'

$sections = [ordered]@{
    security = 'Security'
    added    = 'Added'
    changed  = 'Changed'
    removed  = 'Removed'
    fixed    = 'Fixed'
}

$changelogPath = Join-Path -Path $Root -ChildPath 'CHANGELOG.TXT'
$fragmentFolder = Join-Path -Path $Root -ChildPath 'changelog.d'

$fragments = @(
    if (Test-Path -LiteralPath $fragmentFolder) {
        Get-ChildItem -LiteralPath $fragmentFolder -File -Filter '*.txt' | Sort-Object -Property Name
    }
)
if ($fragments.Count -eq 0) {
    'No changelog fragments to collect.'
    return
}

# Every fragment is checked before anything is written, so a bad one changes nothing.
$entries = [ordered]@{}
foreach ($key in $sections.Keys) {
    $entries[$key] = [System.Collections.Generic.List[string]]::new()
}
foreach ($fragment in $fragments) {
    if ($fragment.Name -notmatch '^[^.]+\.([a-z]+)\.txt$' -or -not $sections.Contains($Matches[1])) {
        throw "$($fragment.Name) is not named <name>.<section>.txt with <section> one of " +
        "$($sections.Keys -join ', ')."
    }
    $section = $Matches[1]
    $lines = @((Get-Content -LiteralPath $fragment.FullName -Raw) -split '\r?\n')
    $first = 0
    while ($first -lt $lines.Count -and $lines[$first].Trim() -eq '') { $first++ }
    $last = $lines.Count - 1
    while ($last -ge $first -and $lines[$last].Trim() -eq '') { $last-- }
    if ($last -lt $first) {
        throw "$($fragment.Name) is empty."
    }
    if ($lines[$first] -match '^\s') {
        throw "$($fragment.Name) must start with an entry in the first column, not an indented line."
    }
    foreach ($line in $lines[$first..$last]) {
        $entries[$section].Add($line.TrimEnd())
    }
}

$text = Get-Content -LiteralPath $changelogPath -Raw
$newline = if ($text -match '\r\n') { "`r`n" } else { "`n" }
$changelog = [System.Collections.Generic.List[string]]::new([string[]]($text -split '\r?\n'))

# The Unreleased block runs from its header to the line before the next version header.
$versionHeader = '^(Unreleased|\d+\.\d+\.\d+.*):\s*$'
if ($changelog[0] -ne 'Unreleased:') {
    $changelog.InsertRange(0, [string[]]@('Unreleased:', ''))
}
$blockEnd = $changelog.Count
for ($i = 1; $i -lt $changelog.Count; $i++) {
    if ($changelog[$i] -match $versionHeader) {
        $blockEnd = $i
        break
    }
}

foreach ($key in $sections.Keys) {
    if ($entries[$key].Count -eq 0) {
        continue
    }
    $title = $sections[$key]
    $header = -1
    for ($i = 1; $i -lt $blockEnd; $i++) {
        if ($changelog[$i] -eq "${title}:") {
            $header = $i
            break
        }
    }

    if ($header -lt 0) {
        # In front of the first later section the block has, or at its end.
        $position = [array]::IndexOf([string[]]@($sections.Keys), $key)
        $later = @($sections.Values | Select-Object -Skip ($position + 1) | ForEach-Object { "${_}:" })
        $at = $blockEnd
        for ($i = 1; $i -lt $blockEnd; $i++) {
            if ($later -contains $changelog[$i]) {
                $at = $i
                break
            }
        }
        $new = [string[]]@("${title}:", ('-' * ($title.Length + 1)), '')
        $changelog.InsertRange($at, $new)
        $blockEnd += $new.Count
        $header = $at
    }

    # The section ends at its first blank line after the underline.
    $end = $header + 2
    while ($end -lt $blockEnd -and $changelog[$end].Trim() -ne '') { $end++ }
    $changelog.InsertRange($end, [string[]]$entries[$key])
    $blockEnd += $entries[$key].Count
}

if ($PSCmdlet.ShouldProcess($changelogPath, "Collect $($fragments.Count) changelog fragments")) {
    [System.IO.File]::WriteAllText($changelogPath, ($changelog -join $newline))
    foreach ($fragment in $fragments) {
        Remove-Item -LiteralPath $fragment.FullName
    }
    "Collected $($fragments.Count) changelog fragments into CHANGELOG.TXT."
}
