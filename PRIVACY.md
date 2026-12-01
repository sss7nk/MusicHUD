# Privacy

SenkifyMH stores its index, preferences, playback position, listening history, favorites, playlist names and Spotify import results on the local machine. The normal profile directory is `%LOCALAPPDATA%\SenkifyMH`. An explicit portable profile stores data beside the extracted app in `Data`. The library can reference files in multiple user-chosen locations.

The app sends a GitHub version-check request only when enabled or invoked. The optional Bandcamp link opens the browser with the selected title and artist. The app contains no ads or telemetry. Keep personal SQLite databases, CSV/JSON exports and audio outside the source tree.

The optional VK Music tab connects to VK when a playlist is opened. SenkifyMH stores the playlist URL in its local preferences. The separate VkWebView profile holds VK cookies and cache. VK manages online playback and handles any sign-in directly.

Imported wallpaper is stored locally as wallpaper.png. A legacy profile upgrade creates a local backup inside SenkifyMH-backups. Do not share either directory publicly.
