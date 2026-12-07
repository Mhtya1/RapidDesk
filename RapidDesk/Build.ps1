param([string]$OutputDirectory = '.trial', [switch]$IncludeUiTests)
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
if (-not $root) { $root = Split-Path -Parent $MyInvocation.MyCommand.Path }
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) { throw 'Microsoft .NET Framework 4.0 or newer is required.' }
$outputDir = Join-Path $root $OutputDirectory
New-Item -ItemType Directory -Force -Path $outputDir | Out-Null
$output = Join-Path $outputDir 'RapidDesk.exe'
$sources = Get-ChildItem -LiteralPath (Join-Path $root 'src') -Filter '*.cs' | Where-Object { $IncludeUiTests -or ($_.Name -ne 'SelfTest.cs' -and $_.Name -ne 'TransportTest.cs') } | ForEach-Object { $_.FullName }
$definitions = @()
if ($IncludeUiTests) { $definitions += '/define:RAPIDDESK_UI_TESTS' }
& $compiler /nologo /target:winexe /platform:x64 /optimize+ /codepage:65001 "/out:$output" "/win32manifest:$root\app.manifest" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Security.dll @definitions $sources
if ($LASTEXITCODE -ne 0) { throw 'Build failed.' }
@'
<?xml version="1.0" encoding="utf-8"?>
<configuration><startup useLegacyV2RuntimeActivationPolicy="true"><supportedRuntime version="v4.0" sku=".NETFramework,Version=v4.0" /></startup></configuration>
'@ | Set-Content -LiteralPath ($output + '.config') -Encoding UTF8
Write-Host "Trial build: $output"
