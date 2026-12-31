#Requires -Version 7.6

BeforeAll {
    $script:collector = Join-Path -Path $PSScriptRoot -ChildPath 'Collect-Changelog.ps1'

    # A repository root in TestDrive with the given CHANGELOG.TXT and fragments.
    function Build-TestRoot {
        [CmdletBinding()]
        [OutputType([string])]
        param (
            [Parameter(Mandatory)]
            [string] $Changelog,

            [hashtable] $Fragments = @{}
        )

        $root = Join-Path -Path $TestDrive -ChildPath ([guid]::NewGuid().ToString('n'))
        $folder = Join-Path -Path $root -ChildPath 'changelog.d'
        New-Item -ItemType Directory -Path $folder -Force | Out-Null
        [System.IO.File]::WriteAllText((Join-Path -Path $root -ChildPath 'CHANGELOG.TXT'), $Changelog)
        foreach ($name in $Fragments.Keys) {
            [System.IO.File]::WriteAllText((Join-Path -Path $folder -ChildPath $name), $Fragments[$name])
        }
        $root
    }

    function Get-Changelog {
        [CmdletBinding()]
        [OutputType([string])]
        param ([Parameter(Mandatory)] [string] $Root)

        [System.IO.File]::ReadAllText((Join-Path -Path $Root -ChildPath 'CHANGELOG.TXT'))
    }

    $script:released = "2.2.0 (2026-11-18):`n`nFixed:`n------`nAn old fix.`n"
}

Describe 'Collect-Changelog' {
    It 'puts each fragment at the end of its section and deletes it' {
        $changelog = "Unreleased:`n`nAdded:`n------`nA feature.`n`nFixed:`n------`nA fix.`n`n$released"
        $root = Build-TestRoot -Changelog $changelog -Fragments @{
            '206-save.fixed.txt'    = "A failed save stops.`n  Second line.`n"
            '100-earlier.fixed.txt' = "An earlier fix.`n"
        }

        & $collector -Root $root | Out-Null

        $expected = "Unreleased:`n`nAdded:`n------`nA feature.`n`nFixed:`n------`nA fix.`n" +
        "An earlier fix.`nA failed save stops.`n  Second line.`n`n$released"
        Get-Changelog -Root $root | Should -BeExactly $expected
        Get-ChildItem -LiteralPath (Join-Path -Path $root -ChildPath 'changelog.d') | Should -BeNullOrEmpty
    }

    It 'creates a missing section in its place, with its underline' {
        $changelog = "Unreleased:`n`nSecurity:`n---------`nA hardening.`n`nFixed:`n------`nA fix.`n`n$released"
        $root = Build-TestRoot -Changelog $changelog -Fragments @{ '1-gone.removed.txt' = "A removal.`n" }

        & $collector -Root $root | Out-Null

        $expected = "Unreleased:`n`nSecurity:`n---------`nA hardening.`n`nRemoved:`n--------`nA removal.`n`n" +
        "Fixed:`n------`nA fix.`n`n$released"
        Get-Changelog -Root $root | Should -BeExactly $expected
    }

    It 'adds a section at the end of the block when no later section exists' {
        $changelog = "Unreleased:`n`nSecurity:`n---------`nA hardening.`n`n$released"
        $root = Build-TestRoot -Changelog $changelog -Fragments @{ '7-x.fixed.txt' = "A fix.`n" }

        & $collector -Root $root | Out-Null

        $expected = "Unreleased:`n`nSecurity:`n---------`nA hardening.`n`nFixed:`n------`nA fix.`n`n$released"
        Get-Changelog -Root $root | Should -BeExactly $expected
    }

    It 'starts an Unreleased block above a released one' {
        $root = Build-TestRoot -Changelog $released -Fragments @{ '7-x.fixed.txt' = "A new fix.`n" }

        & $collector -Root $root | Out-Null

        Get-Changelog -Root $root | Should -BeExactly "Unreleased:`n`nFixed:`n------`nA new fix.`n`n$released"
    }

    It 'leaves the sections of released versions alone' {
        $changelog = "Unreleased:`n`nAdded:`n------`nA feature.`n`n$released"
        $root = Build-TestRoot -Changelog $changelog -Fragments @{ '7-x.fixed.txt' = "A new fix.`n" }

        & $collector -Root $root | Out-Null

        $text = Get-Changelog -Root $root
        $text | Should -BeLike "Unreleased:*Added:*A feature.*Fixed:*A new fix.*2.2.0 (2026-11-18):*"
        ($text -split "`n" | Where-Object { $_ -eq 'An old fix.' }) | Should -HaveCount 1
    }

    It 'keeps CRLF line endings' {
        $changelog = "Unreleased:`r`n`r`nFixed:`r`n------`r`nA fix.`r`n`r`n"
        $root = Build-TestRoot -Changelog $changelog -Fragments @{ '7-x.fixed.txt' = "A new fix.`n" }

        & $collector -Root $root | Out-Null

        $expected = "Unreleased:`r`n`r`nFixed:`r`n------`r`nA fix.`r`nA new fix.`r`n`r`n"
        Get-Changelog -Root $root | Should -BeExactly $expected
    }

    It 'refuses a fragment with an unknown section and changes nothing' {
        $changelog = "Unreleased:`n`nFixed:`n------`nA fix.`n"
        $root = Build-TestRoot -Changelog $changelog -Fragments @{
            '1-a.fixed.txt'  = "A fix.`n"
            '2-b.bugfix.txt' = "Misfiled.`n"
        }

        { & $collector -Root $root } | Should -Throw '*2-b.bugfix.txt*'

        Get-Changelog -Root $root | Should -BeExactly $changelog
        Get-ChildItem -LiteralPath (Join-Path -Path $root -ChildPath 'changelog.d') | Should -HaveCount 2
    }

    It 'refuses an empty fragment and one that starts indented' -ForEach @(
        @{ Name = '1-empty.fixed.txt'; Content = "`n  `n" }
        @{ Name = '1-indented.fixed.txt'; Content = "  continuation first`n" }
    ) {
        $root = Build-TestRoot -Changelog "Unreleased:`n" -Fragments @{ $Name = $Content }

        { & $collector -Root $root } | Should -Throw "*$Name*"
    }

    It 'changes nothing with -WhatIf' {
        $changelog = "Unreleased:`n`nFixed:`n------`nA fix.`n"
        $root = Build-TestRoot -Changelog $changelog -Fragments @{ '1-a.fixed.txt' = "Another.`n" }

        & $collector -Root $root -WhatIf | Out-Null

        Get-Changelog -Root $root | Should -BeExactly $changelog
        Get-ChildItem -LiteralPath (Join-Path -Path $root -ChildPath 'changelog.d') | Should -HaveCount 1
    }

    It 'ignores the folder README and says when there is nothing to collect' {
        $root = Build-TestRoot -Changelog "Unreleased:`n"
        [System.IO.File]::WriteAllText((Join-Path -Path $root -ChildPath 'changelog.d/README.md'), 'x')

        & $collector -Root $root | Should -Be 'No changelog fragments to collect.'
    }
}
