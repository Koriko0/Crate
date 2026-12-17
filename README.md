# Crate • Playlist organiser for Windows

Turn one long song list into playlists for the drive home, the gym, a quiet evening or anything else. Drag the current song onto a playlist and the next track appears. Crate saves your place and keeps a separate text file for each playlist.

**[Download Crate for Windows x64](https://github.com/Koriko0/Crate/releases/latest/download/Crate-Windows.zip)** · [User guide](Guide.txt) · [Sample list](Sample.txt) · [Releases](https://github.com/Koriko0/Crate/releases)

![Crate organising a fictional list into ten colour-coded playlists](Crate.png)

## Organise your first playlist

1. Extract the entire ZIP and run **Crate.exe**. Keep the DLLs and player folder alongside it.
2. Drop in one or more TXT files. Try **Sample.txt** for a quick tour. Check the import preview and save your project.
3. Choose **New playlist**, pick a name and border colour, then drag a song to it. Each track belongs to one playlist at a time.
4. Click the button above the cover to put the next song in the same playlist. **Skip** moves it to the back of the queue. **Ctrl+Z** undoes a change.
5. Open **Playlists folder** to find your updated TXT files. Use **Export TXT** for a separate snapshot to import into Soundiiz.

Click a playlist to review its songs, rename it, change its colour or send a track back to the queue. Crate groups playlists by border colour. Each project keeps its own progress, playlists and undo history.

## Bring your own music list

Use one track per line in a UTF-8 text file. Crate accepts these formats.

- `Artist - Song title`
- `Song title - Artist - YouTube video URL`
- A YouTube or YouTube Music video link by itself

Text-only sorting works offline. With a supported link, you can see artwork and play a 30-second preview with **Space**. Use **Replace** to find another recording. Some videos restrict embedded playback.

Crate saves locally. Opening linked tracks can send video IDs to YouTube for metadata, artwork and playback. Search uses YouTube in WebView2. Crate does not change your streaming account. Keep your personal project files, backups and exports private.

## Requirements

Windows x64, .NET Framework 4.8 and the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/). The Windows build is unsigned.

## Build from source

1. Download the pinned [Microsoft.Web.WebView2 1.0.4402.50 NuGet package](https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4402.50/microsoft.web.webview2.1.0.4402.50.nupkg). Save the package as `WebView2.zip` beside `build.ps1`.
2. In PowerShell on Windows, run `.\build.ps1` from the repository root. The build checks the package SHA-256 and uses the .NET Framework C# compiler.
3. Open `build\Crate\Crate.exe`.

For the sample project checks, close Crate, run `.\build.ps1 -Test` and launch `.\build\Crate\CrateChecks.exe` from the repository root. The checks create a temporary folder named `check-*` and write the outcome to its `result` file.

## Licence

[MIT](LICENSE) © 2026 Koriko0. The bundled Microsoft WebView2 components have separate licence and notice files in the Windows ZIP.
