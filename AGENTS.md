# MusicHUD

MusicHUD is a Windows x64 local audio player and HUD overlay. Keep one playback session and one library. Main-window navigation belongs above the content and the player belongs below it. Keep the three base overlay sizes near 190×32, 245×38 and 310×48 DIPs.

- `src/MusicHUD.Core` holds queue, library, import, persistence and update logic. `src/MusicHUD.App` holds WPF, audio output and Windows integration.
- `tests/MusicHUD.Tests` holds Windows tests. Run `dotnet restore --locked-mode`, `dotnet build -c Release --no-restore` and `dotnet test -c Release --no-build`.
- Treat media and imported metadata as external data. Keep originals intact. Use generated fixtures for tests and public screenshots.
- Keep audio, playlist exports, history, settings, SQLite files, caches, tokens, diagnostics, output packages and private backups physically outside this source tree. Stage only reviewed source files.
- Keep .NET, dependencies and workflows pinned. Audit packages and documentation before staging. Retest behavior, current and prior data, both languages, offline launch and window state for relevant changes.
- Branch from updated `main`. Make a focused commit or PR. Update CHANGELOG and docs. Confirm CI success. Align the executable version, build output and Git tag. Let the release workflow build and then download and verify public artifacts.
- Preserve Git history and published stable releases. Issue a new version for corrections. Read [CONTRIBUTING.md](CONTRIBUTING.md) for release flow.
