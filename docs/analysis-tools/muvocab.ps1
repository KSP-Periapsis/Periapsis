param([string]$Root, [string]$OutDir)

# Corpus-wide string extraction from .mu files, classified.
# Length-prefixed ASCII strings are unambiguous enough to harvest without a full structural decode.

$files = Get-ChildItem -Path $Root -Filter *.mu -Recurse -File
Write-Output "files: $($files.Count)"

$shaders   = @{}
$props     = @{}
$textures  = @{}
$unityTags = @{}
$verOfFile = @{}
$shaderByVer = @{}

foreach ($f in $files) {
    $b = [System.IO.File]::ReadAllBytes($f.FullName)
    $ver = [System.BitConverter]::ToUInt32($b, 4)
    $verOfFile[$f.FullName] = $ver

    $o = 8
    while ($o -lt $b.Length) {
        $len = $b[$o]
        if ($len -lt 2 -or $len -gt 127 -or ($o + 1 + $len) -gt $b.Length) { $o++; continue }
        $ok = $true
        for ($i = $o + 1; $i -lt $o + 1 + $len; $i++) {
            $c = $b[$i]
            if ($c -lt 0x20 -or $c -gt 0x7E) { $ok = $false; break }
        }
        if (-not $ok) { $o++; continue }
        $s = [System.Text.Encoding]::ASCII.GetString($b, $o + 1, $len)

        if ($s -match '^[A-Za-z0-9_]+/[A-Za-z0-9_/ ()\-]+$' -and $s -notmatch '\.(png|mbm|dds|tga|jpg)$') {
            $shaders[$s] = 1 + $(if ($shaders.ContainsKey($s)) { $shaders[$s] } else { 0 })
            $k = "$ver`t$s"
            $shaderByVer[$k] = 1 + $(if ($shaderByVer.ContainsKey($k)) { $shaderByVer[$k] } else { 0 })
        }
        elseif ($s -match '^_[A-Za-z][A-Za-z0-9_]*$') {
            $props[$s] = 1 + $(if ($props.ContainsKey($s)) { $props[$s] } else { 0 })
        }
        elseif ($s -match '\.(png|mbm|dds|tga|jpg|jpeg|truecolor)$') {
            $ext = [System.IO.Path]::GetExtension($s).ToLower()
            $textures[$ext] = 1 + $(if ($textures.ContainsKey($ext)) { $textures[$ext] } else { 0 })
        }
        elseif ($s -in @('Untagged','Ladder','Icon','EditorOnly','MainCamera','Player','GameController','Respawn','Finish')) {
            $unityTags[$s] = 1 + $(if ($unityTags.ContainsKey($s)) { $unityTags[$s] } else { 0 })
        }
        $o = $o + 1 + $len
    }
}

Write-Output "`n=== SHADER NAMES (distinct: $($shaders.Count)) ==="
$shaders.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { "{0,6}  {1}" -f $_.Value, $_.Key }

Write-Output "`n=== MATERIAL PROPERTY NAMES (distinct: $($props.Count)) ==="
$props.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { "{0,6}  {1}" -f $_.Value, $_.Key }

Write-Output "`n=== TEXTURE FILE EXTENSIONS REFERENCED ==="
$textures.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { "{0,6}  {1}" -f $_.Value, $_.Key }

Write-Output "`n=== UNITY TAG STRINGS ==="
$unityTags.GetEnumerator() | Sort-Object Value -Descending | ForEach-Object { "{0,6}  {1}" -f $_.Value, $_.Key }

Write-Output "`n=== SHADER NAME PRESENCE BY FORMAT VERSION ==="
$shaderByVer.GetEnumerator() | Sort-Object Name | ForEach-Object { "{0,6}  ver {1}" -f $_.Value, $_.Key }
