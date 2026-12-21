$ErrorActionPreference = 'Stop'
$publish = Join-Path $PSScriptRoot 'dist\MidiaViewer'
$exe = Join-Path $publish 'MidiaViewer.exe'
if (Get-Process -Name MidiaViewer -ErrorAction SilentlyContinue | Where-Object { $_.Path -eq $exe }) {
    throw "Feche o MidiaViewer antes de atualizar $exe."
}
& (Join-Path $PSScriptRoot 'Translation\Build.ps1')
dotnet publish (Join-Path $PSScriptRoot 'MidiaViewer.csproj') -c Release -r win-x64 --self-contained true -o $publish -p:DebugType=None -p:DebugSymbols=false
if ($LASTEXITCODE -ne 0) { throw 'Falha ao publicar o MidiaViewer.' }
foreach ($file in 'MidiaViewer.exe','MidiaViewer.dll','en\MidiaViewer.resources.dll','es\MidiaViewer.resources.dll','SubtitleTools\midia-translate.exe','SubtitleTools\ffmpeg.exe','SubtitleTools\ffprobe.exe','SubtitleTools\Reviewer\midia-review.exe','SubtitleTools\Reviewer\midia-review.dll','SubtitleTools\Pinyin\pinyin_dict.json','SubtitleTools\Pinyin\phrases_dict.json') {
    $source = Join-Path $PSScriptRoot "bin\Release\net10.0-windows\win-x64\$file"
    if ((Get-FileHash -LiteralPath $source).Hash -ne (Get-FileHash -LiteralPath (Join-Path $publish $file)).Hash) {
        throw "Falha ao verificar $file."
    }
}
Write-Output "Publicado $exe ($((Get-Item -LiteralPath $exe).VersionInfo.ProductVersion))"
