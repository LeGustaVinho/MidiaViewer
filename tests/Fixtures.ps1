param([string]$FFmpeg="ffmpeg")
$ErrorActionPreference="Stop"
$fixtureDir=Join-Path $PSScriptRoot "../artifacts/sample"
New-Item -ItemType Directory -Path "$fixtureDir/sub" -Force | Out-Null
foreach ($ext in "png","jpg","webp","bmp","avif","tiff") {
    & $FFmpeg -loglevel error -y -f lavfi -i "testsrc2=size=640x360" -frames:v 1 "$fixtureDir/frame.$ext"
}
& $FFmpeg -loglevel error -y -f lavfi -i "testsrc2=size=300x400:rate=8" -t 1 "$fixtureDir/sub/loop.gif"
Set-Content -LiteralPath "$fixtureDir/sub/test.srt" -Value "1`n00:00:00,100 --> 00:01:08,000`nTeste"
& $FFmpeg -loglevel error -y -f lavfi -i "testsrc=size=640x360:rate=12" -f lavfi -i "anullsrc=r=44100:cl=stereo" -i "$fixtureDir/sub/test.srt" `
    -map 0:v -map 1:a -map 1:a -map 2:s -metadata:s:a:0 language=por -metadata:s:a:1 language=eng -metadata:s:s:0 language=por `
    -t 70 -c:v libx264 -pix_fmt yuv420p -c:a aac -c:s mov_text "$fixtureDir/sub/movie.mp4"
& $FFmpeg -loglevel error -y -f lavfi -i "testsrc2=size=240x400:rate=12" -t 1.5 -c:v libx264 "$fixtureDir/sub/short.mkv"
Set-Content -LiteralPath "$fixtureDir/sub/broken.jpg" -Value "invalid data"
Set-Content -LiteralPath "$fixtureDir/sub/ignored.txt" -Value "text"
