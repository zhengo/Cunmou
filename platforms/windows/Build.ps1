$ErrorActionPreference='Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$out = Join-Path $root 'out\windows'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw 'Missing .NET Framework C# compiler' }
$exe = Join-Path $out '本地录屏.exe'
& $csc /nologo /codepage:65001 /optimize+ /platform:anycpu /target:winexe "/out:$exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll (Join-Path $PSScriptRoot 'Recorder.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compile failed' }
Get-Item -LiteralPath $exe

