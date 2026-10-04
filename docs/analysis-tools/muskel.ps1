param([string]$Path)

# Extract the "skeleton" of a .mu file: every plausible length-prefixed ASCII string,
# with the four uint32s preceding and following it. Reveals chunk framing quickly.

$b = [System.IO.File]::ReadAllBytes($Path)
Write-Output "file: $Path  ($($b.Length) bytes)"
Write-Output ("magic={0} version={1}" -f [System.BitConverter]::ToUInt32($b,0), [System.BitConverter]::ToUInt32($b,4))

function TryStr([byte[]]$b, [int]$o) {
    if ($o -ge $b.Length) { return $null }
    $len = $b[$o]
    if ($len -lt 1 -or $len -gt 127) { return $null }
    if ($o + 1 + $len -gt $b.Length) { return $null }
    for ($i = $o + 1; $i -lt $o + 1 + $len; $i++) {
        $c = $b[$i]
        if ($c -lt 0x20 -or $c -gt 0x7E) { return $null }
    }
    return [System.Text.Encoding]::ASCII.GetString($b, $o + 1, $len)
}

function U32([byte[]]$b, [int]$o) {
    if ($o -lt 0 -or $o + 4 -gt $b.Length) { return 'oob' }
    return [System.BitConverter]::ToUInt32($b, $o)
}

$o = 8
while ($o -lt $b.Length) {
    $s = TryStr $b $o
    if ($null -ne $s -and $s.Length -ge 3) {
        $before = @(); for ($k = 4; $k -ge 1; $k--) { $before += (U32 $b ($o - 4*$k)) }
        $after  = @(); $ao = $o + 1 + $s.Length
        for ($k = 0; $k -lt 4; $k++) { $after += (U32 $b ($ao + 4*$k)) }
        Write-Output ("0x{0}  [{1}]  `"{2}`"  ->  [{3}]" -f $o.ToString('X4'), ($before -join ' '), $s, ($after -join ' '))
        $o = $ao
        continue
    }
    $o++
}
