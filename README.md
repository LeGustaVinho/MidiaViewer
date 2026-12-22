# MidiaViewer

Browse photos, animated GIFs, and videos on Windows and Android. Watch multiple items in a mosaic, shuffle a playlist, or play a slideshow. Android can open a folder on the phone, stream a Windows library, or combine both. Windows handles subtitle generation and translation.

[Quick start](#quick-start) · [Subtitles](#generate-or-translate-subtitles) · [Android setup](#stream-to-android) · [Controls](#controls) · [Formats](#media-formats) · [Troubleshooting](#troubleshooting) · [Build from source](#build-from-source)

<p align="center">
  <img src="docs/images/welcome.png" width="680" alt="MidiaViewer for Windows welcome screen with Open folder and Choose files actions">
</p>

## Quick start

| Platform | Requirements | How to start |
| --- | --- | --- |
| Windows | Windows x64 | Open `MidiaViewer.exe` in the portable folder. The package includes .NET and the VLC playback engine. |
| Android | Android 10 or later, ARM64 (`arm64-v8a`) | Install `MidiaViewer-Android.apk` and choose **Open phone folder** or [connect to the PC](#stream-to-android). |

If you cloned the repository, [build the packages](#build-from-source) first. The `dist` directory is excluded from version control.

1. **Open your media.** Drag a folder onto the Windows app or press `Ctrl+A` to include its subfolders. To open just a few files, press `Ctrl+D`.
2. **Browse the gallery.** Press `G`, move with `W` `A` `S` `D`, and press `Space` to open a thumbnail. Use `A` and `D` to move between items.
3. **Start a slideshow.** Press `T`. Photos stay on screen for three seconds by default. Videos play to the end and advance automatically. Press `Ctrl+T` to change the photo interval.

**Moving the Windows app?** Copy the entire `dist\MidiaViewer` folder, including the native libraries and the `en` and `es` language folders.

### File Explorer context menu

To add **Open in MidiaViewer** for your Windows account, run `.\MidiaViewer.exe --install-context-menu` in PowerShell from the portable app folder. This keeps your default apps unchanged. Run it again if you move the app.

Right-click one item in File Explorer. On Windows 11, choose **Show more options** to find the command.

- **Folder or empty space inside a folder** opens the folder and its subfolders.
- **Photo or video** opens that file first, even with shuffle on. Use `A` and `D` to browse other media in the same folder. Subfolders stay out of this playlist.

To remove the command, run `.\MidiaViewer.exe --uninstall-context-menu` from the registered app folder before deleting it.

## Browse and play

### Find a specific set of files

Press `V` to open **Filter media**. For example, to find portrait videos at least 30 seconds long, choose **Videos** and **Portrait**, enter `30` in **Min. duration (s)**, then press `Ctrl+S`.

- Combine a file name with extensions such as `jpg, webp`. Under **More filters**, include or exclude subfolders and set file size, width, and height limits.
- Separate folder names with commas. Use a slash for a relative path such as `Trips/Italy`.
- Check the preview count before applying. It can change while MidiaViewer reads dimensions and duration. Files with missing metadata are counted separately.
- Press `Esc` to discard edits. Outside the panel, `Ctrl+V` clears all filters immediately. Opening another folder or file selection also resets them.

### Control the playback order

Press `Shift+G` to see the playlist for the current filters. Click an entry to jump to it, or choose **Go to current** to find the playing item. The gallery stays in folder order even when you shuffle.

Press `R` to shuffle and jump to another item. Each item appears once per cycle. Files discovered during a scan join the unplayed part of the playlist. Press `Shift+R` for a new order or `R` again to return to folder order without leaving the current item.

### Watch a mosaic

On Windows, press **M** or choose **Mosaic** next to the Wi-Fi button. On Android, choose **Mosaic** in the gallery or under **Options** while viewing a file. Enter a count starting at two. The app estimates a limit from memory. If several large videos stutter, try fewer tiles.

The mosaic stays in the main window. The grid uses the current filtered playlist and sizes rows or columns to match the media. **Fill** crops the edges to cover each tile without stretching the image. Choose **Fit** to see the entire image. Each tile advances independently. Photos and GIFs use the slideshow interval. A tile repeats its own file if all other files are on screen. Playback changes leave hidden controls hidden.

- **Windows** — Move the pointer to show each tile’s volume, mute, and next controls. Press **Space** to pause or resume, **F11** for full screen, or **Esc** to exit.
- **Android** — Tap a tile to select it. Its volume, mute, and next controls appear at the bottom. Tap the selected tile again to hide or show the controls. The pause button affects all tiles. Use Back to exit.

### Adjust the view and timing

- **Photos and GIFs.** Zoom, pan, rotate, or mirror the view without changing the original file. Choose **Original** for actual pixels. Clicking the zoom percentage resets zoom within the current display mode.
- **Videos.** Drag the timeline to seek, step through individual frames, change speed from 0.25× to 4×, or select available audio and subtitle tracks.
- **Slideshows.** Set the interval from 0.1 to 86,400 seconds per photo. Opening the gallery pauses the slideshow. Both apps remember separate video end settings for manual playback, slideshows and mosaics. By default, manual playback loops and the other two modes advance.

### Choose what happens when a video ends

On Windows, open the end action menu during a video or press **Shift+T** to cycle through the choices. On Android, open **Options** during playback or use the slideshow dialog. For a mosaic, choose the action when setting the tile count. The setting applies independently to each video.

- **Keep last frame** leaves the final image on screen. Press Play to restart, or use the replay button on a finished mosaic tile.
- **Next item** advances to the next available photo, GIF, or video in playlist order.
- **Repeat video** restarts the same clip.

Photos and GIFs keep their existing slideshow timing. Automatic transitions preserve hidden controls.

## Generate or translate subtitles

**Example.** To create English subtitles for a Chinese video, select the Chinese audio track, set **Source language** to Chinese (`zh`), and set **Subtitle language** to English (`en`). Keep **High quality** and **Qwen3** for local processing. The PC saves `Film.en.srt` next to `Film.mp4`.

1. On Windows, open **Subtitles → Generate or translate** while playing a video. On Android, open **Options → Subtitles → Generate or translate** while connected to the sharing PC.
2. Choose an audio track, a text track embedded in the video, or a matching UTF-8 SRT file. Windows also lets you browse for another SRT. For image subtitles such as PGS, use the audio track instead.
3. Leave the source language on automatic or select the spoken language. The translator infers the language of text. Click **Subtitle language** to search by name or code, such as `pt` for Portuguese. Select a result to translate, or choose **Keep original language** for transcription or extraction.
4. **High quality** is selected by default on both devices. Choose **Fast** for a shorter wait. Extracting an existing text track in its original language skips this choice.
5. In high quality mode, choose **Review and translation**. Both Windows and Android offer Qwen3 and DeepSeek on the PC. Windows can also use an online CLI for one job.
6. Select **Generate subtitles**. The PC handles one job at a time. Keep the Windows generation window open until the job finishes. Closing it cancels that job. For an Android request, keep the PC sharing the same library.

### Save, reuse or compare subtitles

The PC writes a UTF-8 SRT beside the video and loads it if the video is still open. Existing files are preserved. A second English version becomes `Film.en.2.srt`, so you can compare reviewers on the same scene. Text tracks keep their cue times. Styling may change.

To reuse a file, choose a matching SRT such as `Film.srt` or `Film.en.srt` and select **Keep original language**. Windows also offers **Choose another SRT…**. Android lists files associated with the shared video. Both accept UTF-8 SRT files up to 16 MiB.

### Choose a mode

| Quality and reviewer | Audio transcription on the PC | Where review runs | Available from |
| --- | --- | --- | --- |
| High quality · Qwen3 (default) | Whisper Large V3 | Local | Windows and Android |
| High quality · DeepSeek R1 | Whisper Large V3 | Local | Windows and Android |
| High quality · Codex CLI or Antigravity CLI | Whisper Large V3 | [Online text review](#optional-online-review-on-windows) | Windows only, per job |
| Fast | Whisper Small | Local basic checks | Windows and Android |

**Planning for offline use.** Run a job with your chosen mode and language pair while connected. The PC downloads and verifies the required files in `%LOCALAPPDATA%\MidiaViewer\Models`. Allow about 8.1 GB for high quality audio with one local reviewer, plus 1.67 GB if text translation is needed. Switching to the other local reviewer adds about 5 GB. Extracting an embedded text track in its original language needs no AI models.

The PC streams the selected audio track to the end, keeping up to five minutes of audio in memory. [Silero VAD](https://huggingface.co/ggml-org/whisper-vad) (0.9 MB) identifies speech and lets the app carry unfinished phrases into the next block. [Whisper](https://huggingface.co/ggerganov/whisper.cpp) detects the language from speech and transcribes short sections using Vulkan when available or CPU.

- **High quality** uses Whisper Large V3 (3.10 GB) for speech. The PC releases the speech model before loading the selected local reviewer, [Qwen3 8B](https://huggingface.co/Qwen/Qwen3-8B-GGUF) by default or [DeepSeek R1 0528 Qwen3 8B](https://huggingface.co/unsloth/DeepSeek-R1-0528-Qwen3-8B-GGUF). Each Q4_K_M download is about 5.03 GB. The reviewer reads samples across the episode, then checks groups of lines against nearby dialogue and recurring terms. For Mandarin audio it can compare two readings and local pronunciation matches.
- **Fast** uses Whisper Small (488 MB) for speech and skips the semantic reviewer. Both modes include the basic checks described below.

If GPU review fails, the PC retries the remaining lines on CPU, which can be much slower. If the reviewer is unavailable or returns an invalid edit, the app keeps the available draft for those lines. The reviewer cannot change timestamps. If Large V3 is unavailable, the app tries Small.

Review is automatic. Sections with low confidence, repeated phrases or gaps in detected speech get another recognition pass. For English, the app compares direct audio translation with the transcript for coverage and repetitions. Text translation uses [MADLAD-400](https://huggingface.co/google/madlad400-3b-mt) on the CPU (about 1.67 GB including the tokenizer, requires AVX2 and FMA). It checks adjacent lines together and keeps the individual drafts if the combined translation loses cue boundaries. Review adds processing time and can still miss quiet speech or mistranslate names and expressions.

### Optional online review on Windows

Choose [Codex CLI](https://developers.openai.com/codex/noninteractive/) or [Antigravity CLI](https://antigravity.google/docs/cli/reference/) explicitly for each job. Install the corresponding Windows executable (`codex.exe` or `agy.exe`) and sign in to the CLI first. The app checks the executable search path and the usual per-user install locations.

Whisper still processes the audio on the PC. MidiaViewer passes batches of text, including alternate readings, surrounding dialogue and draft translations, to the selected CLI over standard input. The CLI can send the text to its provider using your account and quota. The app leaves file paths, filenames, timestamps, audio and video out of those requests. A failed CLI, timeout or invalid batch leaves the local draft intact. The Windows dialog reports that fallback. Android and the sharing API cannot select either CLI.

## Play local and mixed playlists on Android

1. Choose **Open phone folder** on the connection screen or in the gallery. Grant access to a folder in the system picker. The app scans its subfolders for media.
2. Tap **Shuffle**, then **Playlist** to view the numbered order and file sources. Tap an item to play it or reshuffle the queue. You can do this with the PC turned off.
3. To include Windows files, tap **Add PC** and connect to a shared library. If a PC is already connected, opening a phone folder adds it to the same playlist. Scroll the gallery controls to disconnect the PC or remove the folder from the playlist.
4. If the PC becomes unavailable, local playback continues. The app skips unavailable files and retries the connection in a mixed session. Generating subtitles still requires a video shared by the PC.

## Stream to Android

> [!WARNING]
> Use sharing only on a trusted network. MidiaViewer serves original files over unencrypted HTTP without a password. Any device with access can copy shared files, request subtitles and model downloads, create SRT files beside shared videos, and stop sharing. **Filters do not limit access.** Opening a folder includes its subfolders. Use `Ctrl+D` to select exactly what you want to share.

1. Connect the Android device to Wi-Fi. The PC can use Wi-Fi or Ethernet. Both devices must be on the same IPv4 subnet, and Windows must use the **Private** network profile.
2. Open the files on Windows. Click the Wi-Fi icon next to **Playlist** and confirm **Share over Wi-Fi**. Sharing is off each time you launch the app.
3. Open MidiaViewer on Android. It looks for the PC automatically. If discovery fails, tap **Search again** or use **Manual connection** on the phone. Enter the address shown in the Windows Wi-Fi panel, including the port, for example `192.168.1.20:48765`.
4. Tap a thumbnail to start viewing. You can filter, shuffle, and run a slideshow on the phone independently of playback on the PC.

While sharing is active, opening another folder or file selection on Windows **replaces the shared library**. Previous links expire and the phone loads the new selection.

| To end a session | What to do |
| --- | --- |
| Disconnect only this phone | Scroll through the gallery filter row and tap **Switch PC** or **Disconnect PC** in a mixed session. |
| Disconnect everyone from Windows | Choose **Stop sharing** in the Wi-Fi panel or close MidiaViewer. Minimizing keeps sharing active. |
| Disconnect everyone from Android | Tap the crossed-out Wi-Fi icon in the gallery and confirm **Stop on PC**. This requires Windows app version 1.0.2 or later. The desktop app stays open. |

Restart sharing from the PC whenever you need it again.

## Controls

On Windows, press `F1` or `Tab` to open the searchable shortcut guide. Search for a key, an action, or a combination such as `Ctrl+S` to see how it changes with context. Use **Show alternatives** for additional bindings.

<details>
<summary><strong>Windows · Navigation and playback</strong></summary>

| Keys | Action |
| --- | --- |
| `Ctrl+A` / `Ctrl+D` | Open a folder / choose files |
| `A` / `D` | Previous / next item |
| `G` / `B` / `Shift+G` | Toggle gallery / thumbnail strip / playlist |
| `F` or `F11` / `Shift+F` | Toggle full screen / always on top |
| `C` | Cycle through Fit, Fill, Stretch, and Original |
| `V` / `Ctrl+V` | Edit / clear filters |
| `R` / `Shift+R` | Toggle shuffle / reshuffle |
| `T` / `Ctrl+T` | Toggle slideshow / set seconds per photo |
| `1` / `2` | Shorten / lengthen the photo interval |
| `I` or `Ctrl+E` | Show file information |
| `Ctrl+C` / `Ctrl+R` | Copy the file path / reveal the file in Explorer |
| `Esc` | Close the active panel or leave the current view |
| `Ctrl+W` | Quit MidiaViewer |

</details>

<details>
<summary><strong>Windows · Photo and video shortcuts</strong></summary>

| Input | Photo | Video |
| --- | --- | --- |
| `Space` | Toggle slideshow | Pause or resume |
| `W` / `S` or mouse wheel | Zoom in / out | Raise / lower volume |
| `Ctrl+S` | Reset view | Return to the beginning |
| `X` | Flip vertically | Toggle mute |

**Photos**

| Input | Action |
| --- | --- |
| Drag or hold `Shift` with `W`, `A`, `S`, or `D` | Pan a zoomed image |
| `Z` / `Shift+Z` | Rotate 90° / flip horizontally |

**Videos**

| Keys | Action |
| --- | --- |
| `Q` / `E` | Seek backward / forward 5 seconds |
| `Ctrl+1` / `Ctrl+2` | Seek backward / forward 10 seconds |
| `Shift+Q` / `Shift+E` | Seek backward / forward 30 seconds |
| `3` / `4` | Decrease / increase speed |
| `Ctrl+F` | Pause and advance one frame |
| `Ctrl+X` / `Ctrl+Z` | Cycle audio / subtitle tracks |
| `Shift+T` | Cycle through the three video end actions for the current mode |

</details>

<details>
<summary><strong>Android · Touch gestures</strong></summary>

| Gesture | Action |
| --- | --- |
| Tap once | Show or hide controls |
| Swipe up / down in the middle third | Next / previous item |
| Swipe left / right on a photo or GIF | Next / previous item |
| Pinch or double-tap a photo or GIF | Zoom |
| Drag a zoomed image | Pan without changing items |
| Swipe horizontally on a video | Seek when you release your finger |
| Swipe vertically on the left / right of a video | Adjust brightness / volume |
| Double-tap the left / center / right of a video | Go back 10 seconds / pause or resume / skip ahead 10 seconds |
| Hold the center of a playing video | Temporarily play at 2× if the current speed is lower |
| Press Back | Close a panel, unlock gestures, reset zoom, or return to the gallery |

Open **Options** for display modes, photo rotation and mirroring, video speed, audio tracks, subtitles, and repeat settings.

</details>

## Media formats

The Windows scanner recognizes the following file extensions. Playback, seeking, and track selection depend on the codecs and tracks in each file.

| Media | Extensions |
| --- | --- |
| Images and animated GIFs | `jpg`, `jpeg`, `jfif`, `png`, `bmp`, `gif`, `webp`, `tif`, `tiff`, `heic`, `heif`, `avif` |
| Video | `mp4`, `mkv`, `avi`, `mov`, `wmv`, `webm`, `m4v`, `flv`, `mpeg`, `mpg`, `ts`, `m2ts`, `3gp`, `vob`, `ogv`, `mts`, `m2v`, `3g2`, `asf` |

**Android** streams video in its original format without transcoding. The app hides files it identifies as incompatible, including TIFF images and images over 128 MiB. HEIF and AVIF support depends on the device. Large images are downsampled to at most 4,096 pixels on the longer side for display.

## Preferences and languages

Windows saves the last folder, view, slideshow, shuffle, and playback settings to `%LOCALAPPDATA%\MidiaViewer\preferences.json` when you close the app. Starting without arguments reopens the last folder if it is still available. Choosing individual files leaves the saved folder unchanged. The Windows library and thumbnail cache stay in memory. Android remembers the last manually entered PC address.

Both apps support **English, Portuguese, and Spanish**, with Portuguese as the fallback. Each device follows its own language settings. On Android, you can also choose a per-app language where available.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| Windows cannot find a private network | Check that the trusted Wi-Fi or Ethernet connection has a private IPv4 address and uses the **Private** profile. |
| Android cannot find the PC | Verify that sharing is active and enter the IP address and port manually. Automatic discovery uses mDNS. Guest Wi-Fi may isolate devices from each other. |
| A file is missing from the gallery | Clear filters and let the scan finish. Windows skips inaccessible folders and reparse points such as directory junctions. On Android, check the format and size limits above. |
| A video keeps looping during a slideshow | Press `Shift+T` during a slideshow until **Next item** is selected. |
| A large folder has blank thumbnails | Scroll to the items and allow time for decoding. Windows loads previews on demand and caches up to 160. Damaged files may have no preview. |
| A subtitle file is missing from the list | Check its name, size and UTF-8 encoding. For `Film.mp4`, try `Film.en.srt`. Windows can also open a different SRT directly. |
| The saved subtitles are in the spoken language | Choose the desired language under **Subtitle language**. **Source language** only identifies the input. |
| Model download or SRT save fails | Check internet access and space on the Windows drive for model downloads. For SRT output, check write access and space in the video folder on the PC. |
| Context review takes a long time | The PC may be sharing GPU memory with another application or retrying on the CPU. Choose **Fast** for a shorter run. |
| Windows saved the local draft after a CLI request | Check that `codex.exe` or `agy.exe` is available to the Windows account running MidiaViewer. Verify sign-in and quota, then select the CLI again for a new job. |

## Build from source

Run the following PowerShell commands from the project root. The first build needs access to the package repositories.

### Windows

Use **Windows x64** and the **.NET 10 SDK**. The desktop app uses WPF, LibVLCSharp for playback, Magick.NET and XamlAnimatedGif for images, MediaInfo for metadata, and FFmpeg for video thumbnails.

Install stable Rust for x64 MSVC with the Visual C++ build tools. The publish script builds the local [Candle](https://github.com/huggingface/candle) translator with Cargo, publishes the LLamaSharp reviewer and verifies the pinned [FFmpeg 8.0.1 essentials build](https://github.com/GyanD/codexffmpeg/releases/tag/8.0.1) and [pypinyin pronunciation data](https://pypi.org/project/pypinyin/0.55.0/). Python is unnecessary. Keep the entire `SubtitleTools` directory with the executable.

For development, run `./Translation/Build.ps1` before `dotnet run --project MidiaViewer.csproj`. Repeat the script after changing either the Rust translator or the .NET reviewer.

To publish the self-contained x64 Release package, close any running copy from the output folder and run the project script.

```powershell
./Build.ps1
```

The executable is always at `dist\MidiaViewer\MidiaViewer.exe`. To open a folder with the filter editor visible, pass a folder path and `--filters`.

```powershell
.\dist\MidiaViewer\MidiaViewer.exe "D:\Photos" --filters
```

### Android

Use **JDK 17**, **Android SDK Platform 37**, and the included Gradle Wrapper. Configure the SDK location through `ANDROID_HOME` or `sdk.dir` in `android/local.properties`. The Android app uses Kotlin, Jetpack Compose, libmpv, ImageDecoder, and OkHttp.

Build the ARM64 debug APK and copy it to the distribution folder.

```powershell
.\android\gradlew.bat -p android assembleDebug
if ($LASTEXITCODE -ne 0) { throw "Android build failed" }
New-Item -ItemType Directory -Force -Path dist | Out-Null
Copy-Item -LiteralPath android/app/build/outputs/apk/debug/app-debug.apk -Destination dist/MidiaViewer-Android.apk
```

### Tests

Use the first command for Windows smoke tests and the second for Android unit tests and lint checks.

```powershell
dotnet run --project tests/Smoke.csproj
.\android\gradlew.bat -p android testDebugUnitTest lintDebug
```

<details>
<summary><strong>Desktop UI and local streaming tests</strong></summary>

Generate synthetic media with the full FFmpeg from the published package.

```powershell
./tests/Fixtures.ps1 -FFmpeg ".\dist\MidiaViewer\SubtitleTools\ffmpeg.exe"
dotnet run --project tests/Smoke.csproj -- artifacts/sample --fixtures
dotnet run --project tests/Smoke.csproj -- artifacts/sample --wifi
./tests/CaptionFixtures.ps1
dotnet run --project tests/Smoke.csproj -- artifacts/caption-sample --captions --models
dotnet run --project tests/Smoke.csproj -- artifacts/caption-sample/long.mkv --coverage --pt
```

The caption fixture uses an installed English Windows voice. The coverage test checks a 65-minute video with long silences, speech crossing a buffer boundary and speech in the final seconds. Omit `--pt` for transcription only. Run `--captions` without `--models` to test file handling, the local API and simulated CLI subprocesses without downloading AI weights or contacting a CLI provider.

To compare the local reviewers, use the same short video for both commands. The test uses a temporary copy and prints the resulting subtitles to the terminal. The default target is English. Add `--pt` for Portuguese or use `--fast` for a baseline with Whisper Small.

```powershell
dotnet run --project tests/Smoke.csproj -- "D:\Videos\clip.mp4" --compare
dotnet run --project tests/Smoke.csproj -- "D:\Videos\clip.mp4" --compare --deepseek
```

The `--wifi` test uses the loopback interface. To sample an existing collection, pass its folder path instead of `artifacts/sample` and omit both flags. The test samples up to three files per extension. Only fixture mode captures UI screenshots.

</details>

<details>
<summary><strong>Subtitle test on a connected Android device</strong></summary>

Generate the caption fixtures above. Connect one ARM64 device or emulator with USB debugging enabled. This test uses DeepSeek on the PC and may download models on first use. In one terminal, start the temporary subtitle server.

```powershell
dotnet run --project tests/Smoke.csproj -- artifacts/caption-sample --captions --phone
```

After `READY FOR CAPTION TEST`, run the following commands in a second terminal with Android platform tools on your path. The test requests a Portuguese translation and checks that the player selects the returned SRT.

```powershell
adb reverse tcp:48769 tcp:48769
try {
    .\android\gradlew.bat -p android connectedDebugAndroidTest "-Pandroid.testInstrumentationRunnerArguments.class=br.local.midiaviewer.CaptionTest" "-Pandroid.testInstrumentationRunnerArguments.captions=true"
} finally {
    adb reverse --remove tcp:48769
}
```

</details>

<details>
<summary><strong>Streaming test on a connected Android device</strong></summary>

Generate the fixtures above and connect an ARM64 Android device for debugging. On a trusted private network, start the test server in one terminal.

```powershell
dotnet run --project tests/Smoke.csproj -- artifacts/sample --device
```

This shares five synthetic files on port `48766` for up to five minutes without advertising the service. In a second terminal, replace the example address with the value printed after `READY`.

```powershell
.\android\gradlew.bat -p android connectedDebugAndroidTest "-Pandroid.testInstrumentationRunnerArguments.testServer=192.168.1.20:48766"
```

</details>
