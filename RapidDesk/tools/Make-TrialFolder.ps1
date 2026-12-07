param([string]$BuildDirectory = '.trial-next')
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path -Parent $PSScriptRoot
$destination = Join-Path $projectRoot 'RapidDesk-Trial'
$build = Join-Path $projectRoot $BuildDirectory
if (-not (Test-Path -LiteralPath (Join-Path $build 'RapidDesk.exe'))) { throw 'Build the trial executable first.' }
New-Item -ItemType Directory -Path $destination -Force | Out-Null
foreach ($name in @('RapidDesk.exe', 'RapidDesk.exe.config')) {
    Copy-Item -LiteralPath (Join-Path $build $name) -Destination (Join-Path $destination $name) -Force
}
foreach ($name in @('runtime', 'models', 'licenses')) {
    $targetFolder = Join-Path $destination $name
    New-Item -ItemType Directory -Path $targetFolder -Force | Out-Null
    Get-ChildItem -LiteralPath (Join-Path $projectRoot $name) | Copy-Item -Destination $targetFolder -Recurse -Force
}
New-Item -ItemType Directory -Path (Join-Path $destination 'src') -Force | Out-Null
Copy-Item -LiteralPath (Join-Path $projectRoot 'src\ocr_worker.py') -Destination (Join-Path $destination 'src\ocr_worker.py') -Force
foreach ($name in @('README.md', 'THIRD_PARTY_NOTICES.md', 'requirements-win7.txt')) {
    Copy-Item -LiteralPath (Join-Path $projectRoot $name) -Destination (Join-Path $destination $name) -Force
}
Write-Host "Portable trial folder: $destination"
