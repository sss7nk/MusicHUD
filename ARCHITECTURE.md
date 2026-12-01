# Architecture

`src/SenkifyMH.Core` holds the deterministic playback queue, metadata indexing, import parsing and matching, update selection and versioned persistence. The Windows SQLite provider uses `winsqlite3.dll` installed by Windows. The schema contains one transactionally replaced JSON state document in a `state` table. SQLite schema versions are guarded by `PRAGMA user_version`. Version 1 initializes a new database. First launch makes a separate backup of the legacy MusicHUD profile and copies its database and private files into the SenkifyMH profile. Managed tracks are copied with verified path remapping. External tracks retain their paths.

`src/SenkifyMH.App` hosts WPF, one NAudio output controller and original geometric visuals. Two windows consume the same controller. A dispatcher serializes UI changes. Background library reads are merged on the dispatcher. File watchers debounce changes. WPF track grids recycle rows and the optional VK tab hosts the official player in a WebView2 profile. Release checks use GitHub’s repository ID so renames do not change the endpoint.

Application files, playlists and media indexes use different storage roots. The managed folder defaults to the user's Windows Music folder and can be changed. File references are normalized and original media is left in place during normal indexing. Editing tags changes the library record. Cover decoding is bounded and the current decoded image is kept in memory.

The portable ZIP stores code and dependencies. A switch enables the separate portable data profile. The release manifest is independent of the profile folder. Demo audio is generated from source into an isolated QA directory. See the [privacy requirements](PRIVACY.md).
