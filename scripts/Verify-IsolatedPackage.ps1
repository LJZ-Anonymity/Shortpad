param([string]$PackageRoot = $PSScriptRoot)

$ErrorActionPreference = 'Stop'
$root = [System.IO.Path]::GetFullPath($PackageRoot).TrimEnd([System.IO.Path]::DirectorySeparatorChar)
$prefix = $root + [System.IO.Path]::DirectorySeparatorChar
$manifest = Get-Content -LiteralPath (Join-Path $root 'manifest.json') -Raw | ConvertFrom-Json
$bad = @()
foreach ($entry in $manifest.files) {
    $path = [System.IO.Path]::GetFullPath((Join-Path $root $entry.path))
    if (-not $path.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) -or
        -not (Test-Path -LiteralPath $path -PathType Leaf)) {
        $bad += $entry.path
        continue
    }
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $entry.sha256) {
        $bad += $entry.path
    }
}
if ($bad.Count -gt 0) {
    $bad | ForEach-Object { Write-Error "Missing or changed: $_" }
    exit 1
}
Write-Output "Verified $($manifest.files.Count) files from $($manifest.commit)."
