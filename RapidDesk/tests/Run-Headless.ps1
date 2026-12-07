# No windows, screenshots, clipboard input, personal settings or online API calls.
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
$output = Join-Path $PSScriptRoot 'output'
New-Item -ItemType Directory -Force -Path $output | Out-Null
$cases = @{
    TranslationSessionsTests = @('TranslationSessions.cs')
    TranslationRecallTests = @('TranslationCache.cs', 'Core.cs')
    ClipboardAsyncTests = @('StaWorkQueue.cs', 'Core.cs', 'TransportTest.cs')
    HotkeyPreviewTests = @('HotkeyPreviewSession.cs')
    FloatingWindowTests = @('FloatingWindowPresenter.cs')
    StartupTests = @('Core.cs', 'StartupRegistration.cs')
}
foreach ($name in ($cases.Keys | Sort-Object)) {
    $sources = @((Join-Path $PSScriptRoot ($name + '.cs')))
    $sources += $cases[$name] | ForEach-Object { Join-Path (Join-Path $root 'src') $_ }
    $exe = Join-Path $output ($name + '.exe')
    & $compiler /nologo /target:exe /platform:x64 /codepage:65001 "/out:$exe" /r:System.dll /r:System.Core.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll /r:System.Web.Extensions.dll /r:System.Security.dll $sources
    if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $name" }
    & $exe
    if ($LASTEXITCODE -ne 0) { throw "Test failed: $name" }
}
