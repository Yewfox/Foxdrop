<div align="center">

# Foxdrop

**English** · [简体中文](README.zh-CN.md)

A small player for Windows 10 / 11 that lives alongside your music apps.

<img src="docs/images/player.png" width="720" alt="Foxdrop · Midnight Signal">

[Official website](https://foxdrop.yewfox.cloud/)　·　[**Windows 11**](https://github.com/Yewfox/Foxdrop/releases/latest/download/Foxdrop-Setup.exe)　·　[**Windows 10**](https://github.com/Yewfox/Foxdrop/releases/latest/download/Foxdrop-Setup-Win10.exe)　·　[All releases](https://github.com/Yewfox/Foxdrop/releases)

Windows 10 / 11 x64　·　MIT　·　Yewfox

</div>

| Player settings | Lyrics and motion |
|:---:|:---:|
| ![Settings](docs/images/home.png) | ![Lyrics](docs/images/lyrics.png) |

## Listen without switching windows

- **Control playback** through Windows media sessions. Play, pause and skip tracks, or seek when the source supports it. Collapse the player to a spinning record and hover to expand.
- **Go full screen** from the widget menu or press F11 with the widget focused. Press M to switch between Classic and Lyrics only, and Esc to return. Choose a local picture or use the album colors.
- **Color the visualizer** next to the artist name. Use adaptive contrast, the album palette or a custom color.
- **Follow the words** on the desktop or taskbar. Choose fonts, spacing and motion independently. Word timing depends on the lyric source.
- **Match the music** with cover colors, bass pulses and treble reflections. Save a favorite look as a local configuration code.

## Get started

1. Download and run **Foxdrop-Setup.exe** (Win11) / **Foxdrop-Setup-Win10.exe** (Win10). The .NET runtime is included.
2. For an installation, choose a parent folder with **Browse**. Setup creates **Foxdrop Open** there. Run a newer installer to update in place.
3. Play music in a supported app. Right-click the tray icon to open **Settings** and switch between English and 简体中文.

## Your data

Settings and cache live in `%LOCALAPPDATA%\Foxdrop.Open`, separate from the website edition. This build has no built-in updater, telemetry, announcements or online gallery. Configuration codes are imported and exported locally.

Online lyrics and cover lookup are off by default. If enabled, track details may be sent to NetEase Cloud Music, QQ Music, LRCLIB or the AMLL lyrics repository on GitHub. No songs or lyrics are bundled.

Optional precise sync for NetEase may modify launch shortcuts and open local debugging port 9223. Other programs on the computer may access this port. Use only on a trusted device.

## Build

Install the .NET 8 SDK, Visual Studio 2022 Build Tools with Desktop development with C++, and Windows SDK 10.0.22621 or later. Run `.\build.ps1` in PowerShell to build the native library, run checks and produce `dist\Foxdrop-Setup.exe`.

[MIT](LICENSE) © Yewfox · [Third-party notices](THIRD-PARTY-NOTICES.md)

### Windows 10 compatibility

Windows 10 version 2004 or newer, x64. We recommend 22H2 and a horizontal bottom taskbar. Visual effects follow the player session level and transients. Windows 11 keeps per-process spectrum analysis. Run ./build-win10.ps1 for the Windows 10 installer. Both open-source editions update manually via GitHub.
