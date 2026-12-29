$ErrorActionPreference='Stop'
$root = Split-Path -Parent (Split-Path -Parent $PSScriptRoot)
$exe = Join-Path $root 'out\windows-native-c1\寸眸.exe'
$test = Join-Path $root 'tests-output\c1\native'
New-Item -ItemType Directory -Force -Path $test | Out-Null
# FFmpeg and FFprobe are external QA tools only. Run the app without their PATH entries.
if(Test-Path (Join-Path (Split-Path $exe) 'ffmpeg.exe')){throw 'Remove adjacent FFmpeg for standalone check'}
$savedPath=$env:Path
try{
    $env:Path="$env:WINDIR\System32;$env:WINDIR"
    if(Get-Command ffmpeg.exe -ErrorAction SilentlyContinue){throw 'FFmpeg is still in the system PATH'}
    $p=Start-Process -FilePath $exe -ArgumentList ('--self-test "'+$test+'"') -WindowStyle Hidden -Wait -PassThru
}finally{$env:Path=$savedPath}
$report = Get-Content -LiteralPath (Join-Path $test 'self-test.txt') -Encoding UTF8
$report
if ($p.ExitCode -ne 0) { throw 'App self-test failed' }
$mp4 = Join-Path $test 'synthetic.mp4'
$info = (& ffprobe -v error -show_streams -show_format -of json $mp4 | ConvertFrom-Json)
$streams = @($info.streams)
$duration = [decimal]::Parse($info.format.duration,[Globalization.CultureInfo]::InvariantCulture)
if ($streams.Count -ne 1 -or $streams[0].codec_name -ne 'h264' -or $streams[0].width -ne 320 -or $streams[0].height -ne 180 -or $duration -lt 0.85 -or $duration -gt 1.85) { throw 'Unexpected media format or pause leaked into timeline' }
& ffmpeg -nostdin -v error -xerror -i $mp4 -f null NUL
if ($LASTEXITCODE -ne 0) { throw 'Full decode failed' }
"PASS: H.264 320x180, silent, playable, duration ${duration}s excluding pause"


$gui=Join-Path $test 'gui'
New-Item -ItemType Directory -Force -Path $gui | Out-Null
$fixture=Join-Path $gui 'compression-fixture.mp4'
& ffmpeg -nostdin -v error -xerror -y -f lavfi -i 'testsrc2=size=320x180:rate=30' -f lavfi -i 'anullsrc=r=48000:cl=stereo' -t 3 -c:v libx264 -preset ultrafast -crf 10 -c:a aac $fixture
if ($LASTEXITCODE -ne 0) { throw 'Compression fixture failed' }
$before=Get-FileHash -LiteralPath $fixture -Algorithm SHA256
$savedPath=$env:Path
try{
    $env:Path="$env:WINDIR\System32;$env:WINDIR"
    $g=Start-Process -FilePath $exe -ArgumentList ('--gui-self-test "'+$gui+'"') -WindowStyle Hidden -Wait -PassThru
}finally{$env:Path=$savedPath}
Get-Content -LiteralPath (Join-Path $gui 'gui-self-test.txt') -Encoding UTF8
if ($g.ExitCode -ne 0) { throw 'WinForms button test failed' }
$after=Get-FileHash -LiteralPath $fixture -Algorithm SHA256
if($before.Hash -ne $after.Hash) { throw 'Compression altered source bytes' }
$small=Get-ChildItem -LiteralPath $gui -Filter 'compression-fixture-压缩-*.mp4' | Sort-Object LastWriteTime -Descending | Select-Object -First 1
if (!$small) { throw 'Compressed file missing' }
$meta=(& ffprobe -v error -show_streams -of json $small.FullName | ConvertFrom-Json)
if (@($meta.streams).Count -ne 2 -or $meta.streams[0].width -ne 320 -or $meta.streams[0].height -ne 180 -or $meta.streams[1].codec_name -ne 'aac') { throw 'Compression changed resolution or lost audio' }
& ffmpeg -nostdin -v error -xerror -i $small.FullName -map 0 -f null NUL
if ($LASTEXITCODE -ne 0) { throw 'Compressed file failed external decode' }
$sourceBytes=(Get-Item -LiteralPath $fixture).Length
"PASS: no source changes, original 320x180 and AAC retained, $sourceBytes -> $($small.Length) bytes"