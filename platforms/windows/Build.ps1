$ErrorActionPreference='Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$out = Join-Path $root 'out\windows-native-c1'
New-Item -ItemType Directory -Force -Path $out | Out-Null
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $csc)) { throw 'Missing .NET Framework C# compiler' }
$exe = Join-Path $out '寸眸.exe'
$icon=Join-Path $out 'Cunmou.ico'
& (Join-Path $PSScriptRoot 'Icon.ps1') -Destination $icon
$wpf=Join-Path (Split-Path -Parent $csc) 'WPF'
$marks=foreach($state in 'idle','recording','paused'){
    "/resource:$out\$state.ico,$state.ico"
    "/resource:$out\tray-$state.ico,tray-$state.ico"
}
$marks+="/resource:$out\tray-stopped.ico,tray-stopped.ico"
& $csc "/win32icon:$icon" @marks "/r:$wpf\UIAutomationClient.dll" "/r:$wpf\UIAutomationTypes.dll" "/r:$wpf\WindowsBase.dll" /nologo /codepage:65001 /optimize+ /platform:anycpu /target:winexe "/out:$exe" /r:System.Windows.Forms.dll /r:System.Drawing.dll (Join-Path $PSScriptRoot 'Recorder.cs') (Join-Path $PSScriptRoot 'RecorderLayout.cs') (Join-Path $PSScriptRoot 'MediaSession.cs') (Join-Path $PSScriptRoot 'DesktopFrames.cs') (Join-Path $PSScriptRoot 'Extras.cs') (Join-Path $PSScriptRoot 'BrandIcons.cs') (Join-Path $PSScriptRoot 'ShortcutHint.cs') (Join-Path $PSScriptRoot 'TrayPanel.cs')
if ($LASTEXITCODE -ne 0) { throw 'Compile failed' }
Get-Item -LiteralPath $exe

