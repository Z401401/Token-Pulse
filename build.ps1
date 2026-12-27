$ErrorActionPreference='Stop'
$net=Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$dest=Join-Path $PSScriptRoot 'plugins\token-pulse\TokenPulse.exe'
$source=Get-ChildItem -LiteralPath "$PSScriptRoot\src" -Filter '*.cs'
& "$net\csc.exe" /nologo /optimize+ /target:winexe /platform:x64 /codepage:65001 "/out:$dest" "/lib:$net\WPF" /reference:System.Xaml.dll,WindowsBase.dll,PresentationCore.dll,PresentationFramework.dll,System.Web.Extensions.dll $source.FullName
if($LASTEXITCODE -ne 0){throw 'Compile failed'}
