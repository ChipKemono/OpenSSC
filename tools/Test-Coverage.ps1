<#
.SYNOPSIS
  Runs both test projects with coverage and prints one table: lines and branches covered per project and per file.
.DESCRIPTION
  The two test projects cover the same assemblies from different sides, so their reports are merged
  line by line. The raw Cobertura files and coverage.md are left in TestResults/coverage.
.EXAMPLE
  powershell -ExecutionPolicy Bypass -File tools\Test-Coverage.ps1
#>
param(
    [string]$Configuration = 'Debug',
    # How many of the least covered files to list.
    [int]$Worst = 25,
    # Passed on to the tests, e.g. '--filter-class OpenSSC.Core.Tests.FramingTests'
    [string]$TestArguments = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$results = Join-Path $root 'TestResults\coverage'
if (Test-Path $results) { Remove-Item $results -Recurse -Force }

$extra = $TestArguments.Split(' ', [StringSplitOptions]::RemoveEmptyEntries)
dotnet test --solution "$root\OpenSSC.sln" -c $Configuration --results-directory $results --coverlet --coverlet-output-format cobertura --coverlet-include '[OpenSSC*]*' --coverlet-exclude '[*Tests]*' --coverlet-exclude-by-attribute GeneratedCodeAttribute @extra
$testExit = $LASTEXITCODE
if (-not (Test-Path $results)) { Write-Error 'The tests did not run, so there is no coverage.' }

$lines = @{}      # file -> line -> covered
$branches = @{}   # file -> line -> (covered, total)
foreach ($report in Get-ChildItem $results -Recurse -Filter '*cobertura*.xml') {
    $xml = [xml](Get-Content $report.FullName -Raw)
    $base = @($xml.coverage.sources.source)[0]
    foreach ($class in $xml.SelectNodes('//class')) {
        $path = $class.filename
        if (-not [IO.Path]::IsPathRooted($path)) { $path = Join-Path $base $path }
        if ($path -match '[\\/]obj[\\/]' -or $path -notmatch '[\\/]src[\\/](.+)$') { continue }
        $file = $Matches[1] -replace '\\', '/'
        if (-not $lines[$file]) { $lines[$file] = @{}; $branches[$file] = @{} }
        foreach ($line in $class.SelectNodes('lines/line')) {
            $n = [int]$line.number
            $lines[$file][$n] = [bool]$lines[$file][$n] -or ([int]$line.hits -gt 0)
            if ($line.'condition-coverage' -match '\((\d+)/(\d+)\)') {
                $covered = [int]$Matches[1]; $total = [int]$Matches[2]
                $known = $branches[$file][$n]
                if ($known) { $covered = [Math]::Max($covered, $known[0]); $total = [Math]::Max($total, $known[1]) }
                $branches[$file][$n] = @($covered, $total)
            }
        }
    }
}

function Get-Total($files) {
    $l = 0; $lc = 0; $b = 0; $bc = 0
    foreach ($f in $files) {
        $l += $lines[$f].Count
        $lc += @($lines[$f].Values | Where-Object { $_ }).Count
        foreach ($pair in $branches[$f].Values) { $bc += $pair[0]; $b += $pair[1] }
    }
    $lp = if ($l) { 100 * $lc / $l } else { 100 }
    $bp = if ($b) { 100 * $bc / $b } else { 100 }
    [pscustomobject]@{ Lines = $l; LinePercent = $lp; Branches = $b; BranchPercent = $bp; Missed = $l - $lc }
}
function Format-Row($name, $t) { '| {0} | {1:0.0} % of {2} | {3:0.0} % of {4} |' -f $name, $t.LinePercent, $t.Lines, $t.BranchPercent, $t.Branches }

$out = @('| Project | Lines | Branches |', '|---|---|---|')
foreach ($group in $lines.Keys | Group-Object { $_.Split('/')[0] } | Sort-Object Name) { $out += Format-Row $group.Name (Get-Total $group.Group) }
$out += Format-Row '**All**' (Get-Total $lines.Keys)
$out += '', "Files with the most uncovered lines:", '', '| File | Lines | Branches |', '|---|---|---|'
$lines.Keys | ForEach-Object { [pscustomobject]@{ File = $_; Total = Get-Total @($_) } } |
    Sort-Object { -$_.Total.Missed }, File | Select-Object -First $Worst | ForEach-Object { $out += Format-Row $_.File $_.Total }
$out | Tee-Object -FilePath (Join-Path $results 'coverage.md')
exit $testExit
