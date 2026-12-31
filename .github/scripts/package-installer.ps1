param(
    [Parameter(Mandatory)][string]$PublishDir,
    [Parameter(Mandatory)][string]$OutputDir,
    [Parameter(Mandatory)][ValidatePattern('^\d+\.\d+\.\d+$')][string]$Version,
    [Parameter(Mandatory)][string]$Compiler
)

$ErrorActionPreference = 'Stop'
$publish = (Resolve-Path -LiteralPath $PublishDir).Path
$compilerPath = (Resolve-Path -LiteralPath $Compiler).Path
$script = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../installer/Shortpad.iss')).Path
$icon = (Resolve-Path -LiteralPath (Join-Path $PSScriptRoot '../../Shortpad/icon.ico')).Path
foreach ($file in @('Shortpad.exe', 'Shortpad.dll', 'Shortpad.PluginHost.exe', 'Shortpad.Contracts.dll', 'coreclr.dll')) {
    if (!(Test-Path -LiteralPath (Join-Path $publish $file) -PathType Leaf)) { throw "Missing publish file: $file" }
}
New-Item -ItemType Directory -Force -Path $OutputDir | Out-Null
$output = (Resolve-Path -LiteralPath $OutputDir).Path
$setup = Join-Path $output "Shortpad-$Version-win-x64-setup.exe"
if (Test-Path -LiteralPath $setup) { throw "Installer already exists: $setup" }
& $compilerPath "/DProductVersion=$Version" "/DPublishDir=$publish" "/DIconFile=$icon" "/O$output" $script
if ($LASTEXITCODE -ne 0 -or !(Test-Path -LiteralPath $setup -PathType Leaf)) { throw 'Installer compilation failed.' }
$hash = (Get-FileHash -LiteralPath $setup -Algorithm SHA256).Hash.ToLowerInvariant()
[System.IO.File]::WriteAllText("$setup.sha256", "$hash  $([System.IO.Path]::GetFileName($setup))`n", [System.Text.Encoding]::ASCII)
Write-Host "Packaged $setup"
