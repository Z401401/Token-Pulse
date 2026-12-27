$ErrorActionPreference = 'Stop'
$net = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$src = Join-Path (Split-Path $PSScriptRoot -Parent) 'src'
$out = Join-Path $env:TEMP ('PulseTests-' + [guid]::NewGuid().ToString('N') + '.exe')
$files = @('Reader.cs','PriceFeeds.cs','Pricing.cs','PriceBook.cs','Trend.cs','WindowGeometry.cs','Forecast.cs','Outlook.cs','ModelDirectory.cs') | ForEach-Object { Join-Path $src $_ }
try {
    & "$net\csc.exe" /nologo /target:exe /platform:x64 /codepage:65001 "/out:$out" /reference:System.Web.Extensions.dll $files "$PSScriptRoot\CoreTests.cs"
    if ($LASTEXITCODE -ne 0) { throw 'Test compile failed' }
    & $out
    if ($LASTEXITCODE -ne 0) { throw 'Test run failed' }
} finally {
    if (Test-Path -LiteralPath $out) { Remove-Item -LiteralPath $out }
}
