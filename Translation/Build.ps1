$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot
$tools = Join-Path $root 'artifacts\SubtitleTools'
$cache = Join-Path $root 'artifacts\subs'
New-Item -ItemType Directory -Force $tools, $cache | Out-Null
$zip = Join-Path $cache 'ff.zip'
$hash = 'E2AAEAA0FDBC397D4794828086424D4AAA2102CEF1FB6874F6FFD29C0B88B673'
if (!(Test-Path $zip) -or (Get-FileHash $zip).Hash -ne $hash) {
    Invoke-WebRequest 'https://github.com/GyanD/codexffmpeg/releases/download/8.0.1/ffmpeg-8.0.1-essentials_build.zip' -OutFile $zip
    if ((Get-FileHash $zip).Hash -ne $hash) { throw 'Invalid FFmpeg archive' }
}
Add-Type -AssemblyName System.IO.Compression.FileSystem
$archive = [IO.Compression.ZipFile]::OpenRead($zip)
try {
    foreach ($name in 'bin/ffmpeg.exe','bin/ffprobe.exe','LICENSE') {
        $dest = Join-Path $tools (Split-Path $name -Leaf)
        $entry = $archive.GetEntry("ffmpeg-8.0.1-essentials_build/$name")
        [IO.Compression.ZipFileExtensions]::ExtractToFile($entry, $dest, $true)
    }
} finally { $archive.Dispose() }

# Use only pronunciation data and the license. No Python runtime is required.
$pinyin = Join-Path $cache 'pinyin.zip'
$digest = 'D53B1E8AD2CDB815FB2CB604ED3123372F5A28C6F447571244ACA36FC62A286F'
if (!(Test-Path $pinyin) -or (Get-FileHash $pinyin).Hash -ne $digest) {
    Invoke-WebRequest 'https://files.pythonhosted.org/packages/b9/7b/4cabc76fcc21c3c7d5c671d8783984d30ac9d3bb387c4ba784fca3cdfa3a/pypinyin-0.55.0-py2.py3-none-any.whl' -OutFile $pinyin
    if ((Get-FileHash $pinyin).Hash -ne $digest) { throw 'Invalid pronunciation data' }
}
$archive = [IO.Compression.ZipFile]::OpenRead($pinyin)
$dict = New-Item -ItemType Directory -Force (Join-Path $tools 'Pinyin')
try {
    foreach ($name in 'pypinyin/pinyin_dict.json','pypinyin/phrases_dict.json','pypinyin-0.55.0.dist-info/licenses/LICENSE.txt') {
        $dest = Join-Path $dict.FullName (Split-Path $name -Leaf)
        [IO.Compression.ZipFileExtensions]::ExtractToFile($archive.GetEntry($name), $dest, $true)
    }
} finally { $archive.Dispose() }

$oldFlags = $env:RUSTFLAGS
try {
    $env:RUSTFLAGS = '-C target-feature=+avx2,+fma,+f16c'
    cargo build --locked --release --manifest-path "$PSScriptRoot/Cargo.toml" --target-dir "$cache/target"
    if ($LASTEXITCODE -ne 0) { throw 'Failed to build translator' }
    Copy-Item "$cache/target/release/midia-translate.exe" $tools -Force
} finally { $env:RUSTFLAGS = $oldFlags }

dotnet publish "$root/Reviewer/Reviewer.csproj" -c Release -r win-x64 --self-contained true -o "$tools/Reviewer" -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw 'Failed to publish offline reviewer' }
