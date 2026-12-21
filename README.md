# MidiaViewer

Browse photos, animated GIFs, and videos together on Windows. Open a folder, narrow it down with filters, and play the results as a slideshow. The optional Android companion lets you browse the same files over your local network while the originals stay on your PC.

[Quick start](#quick-start) · [Android setup](#stream-to-android) · [Controls](#controls) · [Formats](#media-formats) · [Troubleshooting](#troubleshooting) · [Build from source](#build-from-source)

<p align="center">
  <img src="docs/images/welcome.png" width="680" alt="MidiaViewer for Windows welcome screen with Open folder and Choose files actions">
</p>

## Quick start

| Platform | Requirements | How to start |
| --- | --- | --- |
| Windows | Windows x64 | Open `MidiaViewer.exe` in the portable folder. The package includes .NET and the VLC playback engine. |
| Android companion | Android 10 or later, ARM64 (`arm64-v8a`), and a Windows PC running MidiaViewer | Install the `MidiaViewer-Android.apk` test build and [connect to the PC](#stream-to-android) on the same private network. |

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

### Adjust the view and timing

- **Photos and GIFs.** Zoom, pan, rotate, or mirror the view without changing the original file. Choose **Original** for actual pixels. Clicking the zoom percentage resets zoom within the current display mode.
- **Videos.** Drag the timeline to seek, step through individual frames, change speed from 0.25× to 4×, or select available audio and subtitle tracks.
- **Slideshows.** Set the interval from 0.1 to 86,400 seconds per photo. Opening the gallery pauses the slideshow. Windows remembers separate video repeat settings for manual playback and slideshows. By default, manual playback loops and slideshows advance.

## Stream to Android

> [!WARNING]
> Use sharing only on a trusted network. MidiaViewer serves original files over unencrypted HTTP without a password. Any device on the same subnet can read or copy shared files and stop sharing. **Filters do not limit access.** Opening a folder includes its subfolders. Use `Ctrl+D` to select exactly what you want to share.

1. Connect the Android device to Wi-Fi. The PC can use Wi-Fi or Ethernet. Both devices must be on the same IPv4 subnet, and Windows must use the **Private** network profile.
2. Open the files on Windows. Click the Wi-Fi icon next to **Playlist** and confirm **Share over Wi-Fi**. Sharing is off each time you launch the app.
3. Open MidiaViewer on Android. It looks for the PC automatically. If discovery fails, tap **Search again** or use **Manual connection** on the phone. Enter the address shown in the Windows Wi-Fi panel, including the port, for example `192.168.1.20:48765`.
4. Tap a thumbnail to start viewing. You can filter, shuffle, and run a slideshow on the phone independently of playback on the PC.

While sharing is active, opening another folder or file selection on Windows **replaces the shared library**. Previous links expire and the phone loads the new selection.

| To end a session | What to do |
| --- | --- |
| Disconnect only this phone | Scroll through the gallery filter row and tap **Switch PC**. |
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
| `Shift+T` | Toggle video repeat for the current playback mode |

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

**Android** streams video in its original format without transcoding. The companion hides files it identifies as incompatible, including TIFF images and images over 128 MiB. HEIF and AVIF support depends on the device. Large images are downsampled to at most 4,096 pixels on the longer side for display.

## Preferences and languages

Windows saves the last folder, view, slideshow, shuffle, and playback settings to `%LOCALAPPDATA%\MidiaViewer\preferences.json` when you close the app. Starting without arguments reopens the last folder if it is still available. Choosing individual files leaves the saved folder unchanged. The Windows library and thumbnail cache stay in memory. Android remembers the last manually entered PC address.

Both apps support **English, Portuguese, and Spanish**, with Portuguese as the fallback. Each device follows its own language settings. On Android, you can also choose a per-app language where available.

## Troubleshooting

| Symptom | What to check |
| --- | --- |
| Windows cannot find a private network | Check that the trusted Wi-Fi or Ethernet connection has a private IPv4 address and uses the **Private** profile. |
| Android cannot find the PC | Verify that sharing is active and enter the IP address and port manually. Automatic discovery uses mDNS. Guest Wi-Fi may isolate devices from each other. |
| A file is missing from the gallery | Clear filters and let the scan finish. Windows skips inaccessible folders and reparse points such as directory junctions. On Android, check the format and size limits above. |
| A video keeps looping during a slideshow | Press `Shift+T` while the video plays in slideshow mode to turn off repeat for that mode. |
| A large folder has blank thumbnails | Scroll to the items and allow time for decoding. Windows loads previews on demand and caches up to 160. Damaged files may have no preview. |

## Build from source

Run the following PowerShell commands from the project root. The first build needs access to the package repositories.

### Windows

Use **Windows x64** and the **.NET 10 SDK**. The desktop app uses WPF, LibVLCSharp for playback, Magick.NET and XamlAnimatedGif for images, MediaInfo for metadata, and FFmpeg for video thumbnails.

To run locally during development, use `dotnet run --project MidiaViewer.csproj`.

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

Generate synthetic media with a full FFmpeg installation. The smaller FFmpeg build bundled with MidiaViewer is intended for thumbnails. Replace the example path with your FFmpeg executable.

```powershell
./tests/Fixtures.ps1 -FFmpeg "C:\ffmpeg\bin\ffmpeg.exe"
dotnet run --project tests/Smoke.csproj -- artifacts/sample --fixtures
dotnet run --project tests/Smoke.csproj -- artifacts/sample --wifi
```

The `--wifi` test uses the loopback interface. To sample an existing collection, pass its folder path instead of `artifacts/sample` and omit both flags. The test samples up to three files per extension. Only fixture mode captures UI screenshots.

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
