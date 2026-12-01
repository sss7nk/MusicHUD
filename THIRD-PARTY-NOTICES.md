# Third-party notices

SenkifyMH source is available under the MIT license. The preview package includes separate upstream libraries:

| Component | Terms | Upstream |
| --- | --- | --- |
| .NET Runtime and Windows Desktop Runtime 10.0.15 | MIT and component-specific notices | [Runtime](https://github.com/dotnet/runtime), [WPF](https://github.com/dotnet/wpf), [WinForms](https://github.com/dotnet/winforms) |
| Microsoft.Data.Sqlite.Core 10.0.8 | MIT | [EF Core](https://github.com/dotnet/efcore) |
| SQLitePCLRaw core and winsqlite3 provider 2.1.11 | Apache 2.0 | [SQLitePCLRaw](https://github.com/ericsink/SQLitePCL.raw/tree/v2.1.11) |
| NAudio 2.3.0 and NAudio.Vorbis 1.5.0 | MIT | [NAudio](https://github.com/naudio/NAudio/tree/v2.3.0), [NAudio.Vorbis](https://github.com/naudio/Vorbis) |
| NVorbis 0.10.4 | MIT | [NVorbis](https://github.com/NVorbis/NVorbis) |
| Microsoft WebView2 SDK 1.0.4370.26 | BSD-style terms and component notices | [NuGet](https://www.nuget.org/packages/Microsoft.Web.WebView2/1.0.4370.26) |
| TagLibSharp 2.3.0 | LGPL 2.1 only | [TagLibSharp exact upstream source](https://github.com/mono/taglib-sharp/tree/b5ae84f2e84087bf160bb0471420200dd2b5d809) |

License texts are in `docs/licenses` in source and `licenses` in the portable distribution. The native SQLite library is supplied by Windows.

TagLibSharp is distributed as its own unmodified DLL. The portable ZIP includes the corresponding upstream library source and build files, excluding tests, example media and examples. A compatible modified TagLibSharp DLL can replace `TagLibSharp.dll`. The app uses managed dynamic linking and does not bundle this library into the executable.

Original logos, generated test audio source and demo UI assets are part of the SenkifyMH project. They include no user music. The xUnit test runner and platform packages are build/test dependencies only.
