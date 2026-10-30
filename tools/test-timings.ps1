# SPDX-License-Identifier: Apache-2.0
# Copyright 2026 Onack and the Periapsis contributors
# Plan 759: run the test suite with the trx logger into a fresh temp folder and print the slowest tests,
# per-class totals and the overall wall time.
# Usage: pwsh tools/test-timings.ps1 [-Solution Periapsis.sln] [-Filter "Tier!=Install"] [-Top 100]
param(
    [string]$Solution = "Periapsis.sln",
    [string]$Filter = "",
    [int]$Top = 100
)
$out = Join-Path ([IO.Path]::GetTempPath()) ("periapsis-timings-" + [Guid]::NewGuid().ToString("N").Substring(0, 8))
New-Item -ItemType Directory -Path $out | Out-Null
$args = @("test", $Solution, "--logger", "trx", "--results-directory", $out)
if ($Filter) { $args += @("--filter", $Filter) }
$sw = [Diagnostics.Stopwatch]::StartNew()
& dotnet @args | Out-Host
$sw.Stop()
$rows = @()
$counts = @{}
foreach ($f in Get-ChildItem $out -Filter *.trx) {
    $xml = [xml](Get-Content $f.FullName)
    $ns = New-Object Xml.XmlNamespaceManager($xml.NameTable)
    $ns.AddNamespace("t", $xml.DocumentElement.NamespaceURI)
    $defs = @{}
    foreach ($d in $xml.SelectNodes("//t:UnitTest", $ns)) { $defs[$d.id] = $d.TestMethod.className }
    foreach ($r in $xml.SelectNodes("//t:UnitTestResult", $ns)) {
        $ts = [TimeSpan]::Parse($r.duration)
        $counts[$r.outcome] = 1 + [int]$counts[$r.outcome]
        $rows += [pscustomobject]@{ Ms = $ts.TotalMilliseconds; Class = $defs[$r.testId]; Test = $r.testName; Outcome = $r.outcome }
    }
}
"`nSlowest $Top tests (ms):"
$rows | Sort-Object Ms -Descending | Select-Object -First $Top | ForEach-Object { "{0,10:N0}  {1}" -f $_.Ms, $_.Test }
"`nPer-class totals (ms, tests):"
$rows | Group-Object Class | ForEach-Object { [pscustomobject]@{ Ms = ($_.Group | Measure-Object Ms -Sum).Sum; N = $_.Count; Class = $_.Name } } |
    Sort-Object Ms -Descending | Select-Object -First $Top | ForEach-Object { "{0,10:N0}  {1,5}  {2}" -f $_.Ms, $_.N, $_.Class }
"`nOutcomes: " + (($counts.GetEnumerator() | ForEach-Object { "$($_.Key)=$($_.Value)" }) -join ", ")
"Sum of test durations (s): {0:N1}" -f (($rows | Measure-Object Ms -Sum).Sum / 1000)
"Wall time (s): {0:N1}" -f $sw.Elapsed.TotalSeconds
"Results: $out"
