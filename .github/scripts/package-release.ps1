param(
    [Parameter(Mandatory)][string]$PublishDir,
    [Parameter(Mandatory)][string]$OutputDir,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version
)

$ErrorActionPreference = 'Stop'
$required = @(
    'Shortpad.exe', 'Shortpad.dll', 'Shortpad.deps.json', 'Shortpad.runtimeconfig.json',
    'Shortpad.PluginHost.exe', 'Shortpad.PluginHost.dll', 'Shortpad.PluginHost.deps.json',
    'Shortpad.PluginHost.runtimeconfig.json', 'Shortpad.Contracts.dll', 'coreclr.dll',
    'PresentationFramework.dll', 'e_sqlite3.dll', 'uiohook.dll',
    'LICENSE', 'THIRD_PARTY_LICENSES.md', 'ComponentLicenses.txt'
)
foreach ($file in $required) {
    if (!(Test-Path -LiteralPath (Join-Path $PublishDir $file) -PathType Leaf)) {
        throw "Missing publish file: $file"
    }
}
foreach ($name in @('Shortpad', 'Shortpad.PluginHost')) {
    $config = Get-Content -Raw -LiteralPath (Join-Path $PublishDir "$name.runtimeconfig.json") | ConvertFrom-Json
    if ('Microsoft.NETCore.App' -notin $config.runtimeOptions.includedFrameworks.name) {
        throw "$name is not self-contained"
    }
}
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$zip = Join-Path $OutputDir "Shortpad-$Version-win-x64.zip"
if (Test-Path -LiteralPath $zip) { throw "Package already exists: $zip" }
[System.IO.Compression.ZipFile]::CreateFromDirectory((Resolve-Path -LiteralPath $PublishDir).Path, [System.IO.Path]::GetFullPath($zip))
$hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
[System.IO.File]::WriteAllText("$zip.sha256", "$hash  $([System.IO.Path]::GetFileName($zip))`n", [System.Text.Encoding]::ASCII)
Write-Host "Packaged $zip"
