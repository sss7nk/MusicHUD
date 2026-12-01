# MusicHUD

[Русский](README.ru.md) · [Releases](https://github.com/sss7nk/MusicHUD/releases)

MusicHUD is an offline local audio player for Windows with a small geometric overlay. A single playback session drives the overlay and the full-width library window. Close the player window to keep the overlay and audio running. Use the tray icon to exit.

![Music library](docs/screenshots/player-en.png)

![Compact overlay](docs/screenshots/overlay.png) ![Expanded overlay](docs/screenshots/overlay-expanded.png)

## Install

1. Download the Windows x64 portable ZIP and its matching `SHA256SUMS.txt` from the same release.
2. Run `Get-FileHash -Algorithm SHA256 <path-to-zip>` and compare the result with the checksum in the release.
3. Extract the ZIP and open `MusicHUD.exe`. The app includes the .NET Desktop Runtime. The preview build is unsigned.
4. Choose **Add files** to index individual tracks or **Choose folder** to watch a folder. **Import → Copy to music folder** puts copies in the managed music folder.

The main app works offline. WAV, MP3, Vorbis in OGG, FLAC and unprotected M4A are accepted. Windows Media Foundation supplies the FLAC and M4A decoders. Playback depends on compatible OS decoders and the audio device. The home page, sortable library, favorite tracks, local playlists, import and settings use horizontal navigation.

| Shortcut | Action |
| --- | --- |
| Ctrl+Alt+Space | Play or pause |
| Ctrl+Alt+Left / Right | Previous / next |
| Ctrl+Alt+H / D | Show or hide / expand overlay |
| Ctrl+Alt+M | Open player |
| Ctrl+Alt+L | Toggle click-through |

The Spotify importer reads account-export JSON and Exportify CSV. It compares title, artist, album and duration where supplied. Review uncertain matches and choose local files before saving a playlist. Missing tracks can be browsed with a deliberate Bandcamp search. No audio is transferred by Spotify list import.

Data goes to `%LOCALAPPDATA%\MusicHUD`. To carry your library database together with an unpacked copy of the app, explicitly launch with `MusicHUD.exe --portable`. That profile stores its database in `Data` beside the executable and still references individual audio paths. Use Settings to export a private backup. Preserve local data while replacing app binaries and keep private backups out of public reports.

## Build and maintain

Install the SDK in [global.json](global.json). From the repository root in PowerShell:

    dotnet restore --locked-mode
    dotnet build -c Release --no-restore
    dotnet test -c Release --no-build
    ./scripts/Publish.ps1 -OutputDirectory <empty-backup-independent-directory>

See [CONTRIBUTING.md](CONTRIBUTING.md) for branch, CI and release workflow, [ARCHITECTURE.md](ARCHITECTURE.md) for the application boundaries, and [ROADMAP.md](ROADMAP.md) for preview limitations. [Privacy](PRIVACY.md) · [Security](SECURITY.md) · [Third-party notices](THIRD-PARTY-NOTICES.md).
