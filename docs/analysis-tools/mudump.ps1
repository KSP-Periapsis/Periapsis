param([string]$Path, [int]$Start = 0, [int]$End = -1)

$b = [System.IO.File]::ReadAllBytes($Path)
if ($End -lt 0 -or $End -gt $b.Length) { $End = $b.Length }

function StrAt([byte[]]$b, [int]$o) {
    # .NET BinaryWriter 7-bit-encoded length prefix
    $len = 0; $shift = 0; $p = $o
    while ($true) {
        if ($p -ge $b.Length) { return $null }
        $c = $b[$p]; $p++
        $len = $len -bor (($c -band 0x7F) -shl $shift)
        if (($c -band 0x80) -eq 0) { break }
        $shift += 7
        if ($shift -gt 21) { return $null }
    }
    if ($len -lt 1 -or $len -gt 128 -or ($p + $len) -gt $b.Length) { return $null }
    for ($i = $p; $i -lt $p + $len; $i++) {
        if ($b[$i] -lt 0x20 -or $b[$i] -gt 0x7E) { return $null }
    }
    return @{ S = [System.Text.Encoding]::ASCII.GetString($b, $p, $len); Total = ($p - $o) + $len }
}

Write-Output ("{0,8}  {1,12}  {2,16}  {3}" -f 'offset', 'uint32', 'float', 'string?')
for ($o = $Start; $o -lt $End; $o += 4) {
    if ($o + 4 -gt $b.Length) { break }
    $u = [System.BitConverter]::ToUInt32($b, $o)
    $f = [System.BitConverter]::ToSingle($b, $o)
    $fs = if ([double]::IsNaN($f) -or [double]::IsInfinity($f)) { 'nan/inf' }
          elseif ($f -ne 0 -and ([math]::Abs($f) -lt 1e-6 -or [math]::Abs($f) -gt 1e9)) { 'denorm' }
          else { $f.ToString('0.######') }
    $st = StrAt $b $o
    $ss = if ($null -ne $st) { "`"$($st.S)`" (+$($st.Total))" } else { '' }
    Write-Output ("{0,8}  {1,12}  {2,16}  {3}" -f "0x$($o.ToString('X4'))", $u, $fs, $ss)
}
