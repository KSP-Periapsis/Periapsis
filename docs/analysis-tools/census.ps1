param([string]$Root, [string]$OutDir, [string]$Filter = "*.cfg")

# Structural census of KSP .cfg data files.
# Token-oriented: braces are tokens that may share a line with other braces.
# Indentation is NOT used to infer nesting.

$files = Get-ChildItem -Path $Root -Filter $Filter -Recurse -File
Write-Output "files: $($files.Count)"

$nodePaths   = @{}
$keysByPath  = @{}
$topLevel    = @{}
$anomalies   = [System.Collections.Generic.List[string]]::new()
$maxDepth    = 0
$multiBrace  = 0
$emptyValues = 0
$dupKeyNodes = 0
$rootKeys    = 0
$valueWithTab = 0

foreach ($f in $files) {
    $lines = [System.IO.File]::ReadAllLines($f.FullName)
    $stack = [System.Collections.Generic.List[string]]::new()
    $localKeys = [System.Collections.Generic.List[hashtable]]::new()
    $pendingName = $null
    $lineNo = 0

    foreach ($raw in $lines) {
        $lineNo++
        $line = $raw -replace "^﻿", ""
        $ci = $line.IndexOf('//')
        if ($ci -ge 0) { $line = $line.Substring(0, $ci) }
        if ($line.Trim().Length -eq 0) { continue }

        $eq = $line.IndexOf('=')
        $ob = $line.IndexOf('{')
        $isPair = ($eq -ge 0) -and (($ob -lt 0) -or ($eq -lt $ob))

        if ($isPair) {
            $k = $line.Substring(0, $eq).Trim()
            $v = $line.Substring($eq + 1)
            # trailing close braces after a pair
            $closes = 0
            $v = $v.TrimEnd()
            while ($v.EndsWith('}')) { $closes++; $v = $v.Substring(0, $v.Length - 1).TrimEnd() }
            $v = $v.Trim()
            if ($v.Length -eq 0) { $emptyValues++ }
            if ($v.Contains("`t")) { $valueWithTab++ }

            $path = if ($stack.Count -gt 0) { ($stack -join '/') } else { '<file-root>' }
            if (-not $keysByPath.ContainsKey($path)) { $keysByPath[$path] = @{} }
            $keysByPath[$path][$k] = 1 + $(if ($keysByPath[$path].ContainsKey($k)) { $keysByPath[$path][$k] } else { 0 })

            if ($stack.Count -gt 0) {
                $kt = $localKeys[$localKeys.Count - 1]
                $kt[$k] = 1 + $(if ($kt.ContainsKey($k)) { $kt[$k] } else { 0 })
            } else {
                $rootKeys++
            }
            $pendingName = $null

            if ($closes -gt 1) { $multiBrace++ }
            for ($i = 0; $i -lt $closes; $i++) {
                if ($stack.Count -eq 0) { $anomalies.Add("$($f.Name):${lineNo}: unmatched close brace"); break }
                $kt = $localKeys[$localKeys.Count - 1]
                if (($kt.Values | Where-Object { $_ -gt 1 } | Measure-Object).Count -gt 0) { $dupKeyNodes++ }
                $localKeys.RemoveAt($localKeys.Count - 1)
                $stack.RemoveAt($stack.Count - 1)
            }
            continue
        }

        # brace / bare-name territory: walk the characters
        $braceCount = ([regex]::Matches($line, '[\{\}]')).Count
        if ($braceCount -gt 1) { $multiBrace++ }
        $tok = ''
        foreach ($ch in $line.ToCharArray()) {
            if ($ch -eq '{') {
                $nm = $tok.Trim(); $tok = ''
                if ($nm.Length -gt 0) { $pendingName = $nm }
                if ($null -eq $pendingName) {
                    $anomalies.Add("$($f.Name):${lineNo}: open brace with no preceding name")
                    $pendingName = '<anon>'
                }
                $stack.Add($pendingName)
                $localKeys.Add(@{})
                if ($stack.Count -gt $maxDepth) { $maxDepth = $stack.Count }
                $path = ($stack -join '/')
                $nodePaths[$path] = 1 + $(if ($nodePaths.ContainsKey($path)) { $nodePaths[$path] } else { 0 })
                if ($stack.Count -eq 1) { $topLevel[$pendingName] = 1 + $(if ($topLevel.ContainsKey($pendingName)) { $topLevel[$pendingName] } else { 0 }) }
                $pendingName = $null
            }
            elseif ($ch -eq '}') {
                $tok = ''
                if ($stack.Count -eq 0) { $anomalies.Add("$($f.Name):${lineNo}: unmatched close brace"); continue }
                $kt = $localKeys[$localKeys.Count - 1]
                if (($kt.Values | Where-Object { $_ -gt 1 } | Measure-Object).Count -gt 0) { $dupKeyNodes++ }
                $localKeys.RemoveAt($localKeys.Count - 1)
                $stack.RemoveAt($stack.Count - 1)
            }
            else { $tok += $ch }
        }
        $nm = $tok.Trim()
        if ($nm.Length -gt 0) { $pendingName = $nm }
    }
    if ($stack.Count -ne 0) { $anomalies.Add("$($f.Name): EOF with $($stack.Count) node(s) unclosed") }
}

Write-Output "maxDepth: $maxDepth"
Write-Output "linesWithMultipleBraces: $multiBrace"
Write-Output "emptyValues: $emptyValues"
Write-Output "valuesContainingTab: $valueWithTab"
Write-Output "rootLevelKeyValuePairs: $rootKeys"
Write-Output "nodesWithDuplicateKeys: $dupKeyNodes"
Write-Output "anomalies: $($anomalies.Count)"
Write-Output "distinct node paths: $($nodePaths.Count)"

$nodePaths.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { "$($_.Value)`t$($_.Key)" } | Set-Content -Encoding utf8 "$OutDir\node-paths.txt"
$topLevel.GetEnumerator()  | Sort-Object Value -Descending | ForEach-Object { "$($_.Value)`t$($_.Key)" } | Set-Content -Encoding utf8 "$OutDir\top-level.txt"
$anomalies | Set-Content -Encoding utf8 "$OutDir\anomalies.txt"

$sb = [System.Text.StringBuilder]::new()
foreach ($p in ($keysByPath.Keys | Sort-Object)) {
    [void]$sb.AppendLine("### $p")
    foreach ($kv in ($keysByPath[$p].GetEnumerator() | Sort-Object Value -Descending)) {
        [void]$sb.AppendLine("$($kv.Value)`t$($kv.Key)")
    }
    [void]$sb.AppendLine()
}
Set-Content -Encoding utf8 "$OutDir\keys-by-path.txt" $sb.ToString()
Write-Output "written to $OutDir"
