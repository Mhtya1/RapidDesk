param(
    [string]$SevenZip = 'C:\Program Files\7-Zip\7z.exe',
    [string]$UcrtDir = 'C:\Program Files (x86)\Windows Kits\10\Redist\ucrt\DLLs\x64',
    [string]$SdkLicense = 'C:\Program Files (x86)\Windows Kits\10\Licenses\10.0.26100.0\sdk_license.rtf'
)
$ErrorActionPreference = 'Stop'
$scriptDir = Split-Path -Parent $MyInvocation.MyCommand.Path
$projectRoot = Split-Path -Parent $scriptDir
foreach ($required in @($SevenZip, $UcrtDir, $SdkLicense)) { if (-not (Test-Path -LiteralPath $required)) { throw "Missing development dependency: $required" } }
$archive = Join-Path $projectRoot '.cache\vc_redist2019.x64.exe'
if (-not (Test-Path -LiteralPath $archive)) {
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]3072
    Invoke-WebRequest 'https://aka.ms/vs/16/release/vc_redist.x64.exe' -OutFile $archive
}
$signature = Get-AuthenticodeSignature -LiteralPath $archive
if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Subject -notmatch 'Microsoft Corporation') { throw 'Microsoft redistributable signature validation failed.' }
& py -3 (Join-Path $scriptDir 'prepare_native.py') $SevenZip $UcrtDir $SdkLicense
if ($LASTEXITCODE -ne 0) { throw 'Native runtime preparation failed.' }
