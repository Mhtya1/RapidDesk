# Run once on a development computer with Python 3.8+ and pip.
# Trial clients use the resulting runtime folder and do not need pip.
param(
    [string]$IndexUrl = 'https://pypi.org/simple',
    [string]$SevenZip = 'C:\Program Files\7-Zip\7z.exe',
    [string]$UcrtDir = 'C:\Program Files (x86)\Windows Kits\10\Redist\ucrt\DLLs\x64',
    [string]$SdkLicense = 'C:\Program Files (x86)\Windows Kits\10\Licenses\10.0.26100.0\sdk_license.rtf'
)
$ErrorActionPreference = 'Stop'
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$projectRoot = Split-Path -Parent $scriptDir
$cacheDir = Join-Path $projectRoot '.cache'
New-Item -ItemType Directory -Force -Path $cacheDir | Out-Null
$archive = Join-Path $cacheDir 'python-3.8.10-embed-amd64.zip'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]3072
if (-not (Test-Path -LiteralPath $archive)) {
    Invoke-WebRequest 'https://www.python.org/ftp/python/3.8.10/python-3.8.10-embed-amd64.zip' -OutFile $archive
}
& py -3 -m pip download --index-url $IndexUrl --dest (Join-Path $cacheDir 'wheels-win7') --only-binary=:all: --platform win_amd64 --python-version 38 --implementation cp --abi cp38 -r (Join-Path $projectRoot 'requirements-win7.txt')
if ($LASTEXITCODE -ne 0) { throw 'Wheel download failed.' }
& py -3 (Join-Path $scriptDir 'install_wheels.py')
if ($LASTEXITCODE -ne 0) { throw 'Runtime preparation failed.' }
& py -3 -m pip download --index-url $IndexUrl --no-deps --dest (Join-Path $cacheDir 'model-provenance') rapidocr-onnxruntime==1.2.3
if ($LASTEXITCODE -ne 0) { throw 'Model source download failed.' }
& py -3 (Join-Path $scriptDir 'prepare_models.py')
if ($LASTEXITCODE -ne 0) { throw 'Model preparation failed.' }
& py -3 -m pip download --index-url $IndexUrl --no-deps --dest (Join-Path $cacheDir 'wheels-minimal') --only-binary=:all: --platform win_amd64 --python-version 38 --implementation cp --abi cp38 opencv-python-headless==4.5.5.64
if ($LASTEXITCODE -ne 0) { throw 'Minimal OpenCV download failed.' }
& (Join-Path $scriptDir 'Prepare-Native.ps1') -SevenZip $SevenZip -UcrtDir $UcrtDir -SdkLicense $SdkLicense
& (Join-Path $projectRoot 'runtime\python.exe') -c 'import rapidocr_onnxruntime, onnxruntime, cv2; print("RapidOCR ready", onnxruntime.__version__, cv2.__version__)'
if ($LASTEXITCODE -ne 0) { throw 'Runtime validation failed. See README for Windows runtime prerequisites.' }
