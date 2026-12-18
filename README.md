# Crate • Playlist organiser for Windows

Paste a **YouTube or YouTube Music playlist link** and organise your songs into colour-coded playlists. Drag a track onto a playlist to move straight to the next song. Crate saves your place and keeps a separate TXT file for each playlist.

**[Download Crate for Windows x64](https://github.com/Koriko0/Crate/releases/latest/download/Crate-Windows.zip)** · [User guide](Guide.txt) · [Sample list](Sample.txt) · [Releases](https://github.com/Koriko0/Crate/releases)

## Import a playlist by link

1. Extract the Windows ZIP and open **Crate.exe**. Keep the DLLs and player folder alongside it.
2. Copy the share link for a **public or unlisted** YouTube or YouTube Music playlist. Paste it into Crate and select **Import playlist**. No API key is needed.
3. Compare the entry count with YouTube. Crate removes duplicate video IDs and keeps tracks with missing details as links. **Save report** lists those links when available.
4. Select **Review tracks**. Choose **Save source TXT** for a reusable copy or **Create project** to start sorting.

> **Check long playlists.** YouTube’s embedded player can return only part of a playlist. In testing, one long list returned 200 entries. Hidden or unavailable tracks may be omitted. If the count is short, import a complete TXT list instead. Private playlists and generated Mixes are unsupported.

![Crate with the playlist URL field, Import playlist button and TXT import option](Import.png)

## Organise your songs

1. Start from a link, drop in one or more TXT files, or open a saved project.
2. For a quick offline tour, drag **Sample.txt** into Crate and save the project.
3. Choose **New playlist**, pick a name and border colour, then drag a song to it. Each track belongs to one playlist at a time.
4. Click the button above the cover to put the next song in the same playlist. **Skip** moves it to the back of the queue. **Ctrl+Z** undoes a change.
5. Open **Playlists folder** to find your updated TXT files. Use **Export TXT** for a separate snapshot to import into Soundiiz.

Click a playlist to review its songs, rename it, change its colour or send a track back to the queue. Crate groups playlists by border colour. Each project keeps its own progress, playlists and undo history.

![Crate organising a fictional list into ten colour-coded playlists](Crate.png)

## Import from TXT

Use one track per line in a UTF-8 text file. Crate accepts these formats.

- `Artist - Song title`
- `Song title - Artist - YouTube video URL`
- A YouTube or YouTube Music video link by itself

Text-only sorting works offline. With a supported link, you can see artwork and play a 30-second preview with **Space**. Use **Replace** to find another recording. Some videos restrict embedded playback.

Crate saves locally. Importing a playlist or opening linked tracks sends playlist or video IDs to YouTube for metadata, artwork and playback. Search uses YouTube in WebView2. Crate does not change your streaming account. Keep your personal project files, backups and exports private.

## Requirements

Windows x64, .NET Framework 4.8 and the [Microsoft Edge WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/). The Windows build is unsigned.

## Build from source

1. Download the pinned [Microsoft.Web.WebView2 1.0.4402.50 NuGet package](https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/1.0.4402.50/microsoft.web.webview2.1.0.4402.50.nupkg). Save the package as `WebView2.zip` beside `build.ps1`.
2. In PowerShell on Windows, run `.\build.ps1` from the repository root. The build checks the package SHA-256 and uses the .NET Framework C# compiler.
3. Open `build\Crate\Crate.exe`.

For the sample project checks, close Crate, run `.\build.ps1 -Test` and launch `.\build\Crate\CrateChecks.exe` from the repository root. The checks create a temporary folder named `check-*` and write the outcome to its `result` file.

## Licence

[MIT](LICENSE) © 2026 Koriko0. The bundled Microsoft WebView2 components have separate licence and notice files in the Windows ZIP.
