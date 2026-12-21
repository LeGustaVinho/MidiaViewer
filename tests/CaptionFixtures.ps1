$ErrorActionPreference = "Stop"
$dir = New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot "../artifacts/caption-sample")
$voice = New-Object -ComObject SAPI.SpVoice
$english = $voice.GetVoices("Language=409")
if (!$english.Count) { throw "Install an English (United States) desktop speech voice." }
$voice.Voice = $english.Item(0)
$wav = New-Object -ComObject SAPI.SpFileStream
$wav.Open("$dir/speech.wav", 3)
try {
    $voice.AudioOutputStream = $wav
    $voice.Speak("Good morning. The weather is beautiful today. Let's go for a walk in the park.") | Out-Null
} finally { $wav.Close() }
@'
1
00:00:00,450 --> 00:00:02,080
Good morning.

2
00:00:02,140 --> 00:00:04,550
The weather is beautiful today.
'@ | Set-Content "$dir/speech.en.srt" -Encoding UTF8
& "$PSScriptRoot/../dist/MidiaViewer/SubtitleTools/ffmpeg.exe" -v error -y -f lavfi -i 'color=c=teal:s=320x240:r=10:d=7' `
    -i "$dir/speech.wav" -i "$dir/speech.en.srt" -map 0:v -map 1:a -map 2:s `
    -metadata:s:a:0 language=eng -metadata:s:s:0 language=eng -c:v libx264 -c:a flac -c:s srt "$dir/speech.mkv"
if ($LASTEXITCODE) { throw "FFmpeg failed" }

# Speech at the beginning, across a five-minute read boundary, after long
# silence, and in the final partial buffer beyond the one-hour mark.
& "$PSScriptRoot/../dist/MidiaViewer/SubtitleTools/ffmpeg.exe" -v error -y -f lavfi -i 'color=c=teal:s=160x90:r=1:d=3909' `
    -i "$dir/speech.wav" -filter_complex '[1:a]aresample=16000,asplit=4[a][b][c][d];[a]adelay=1000[a1];[b]adelay=298000[b1];[c]adelay=1980000[c1];[d]adelay=3902000[d1];[a1][b1][c1][d1]amix=inputs=4:normalize=0[out]' `
    -map 0:v -map '[out]' -c:v libx264 -preset ultrafast -c:a flac "$dir/long.mkv"
if ($LASTEXITCODE) { throw "Long fixture failed" }
