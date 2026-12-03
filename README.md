# PulseDL — Universal Media Downloader

Modern Windows desktop application for downloading **MP4** videos and **MP3** audio from **YouTube, TikTok, Instagram, X/Twitter, Facebook, SoundCloud**, and **1,000+ supported sites**, powered by `.NET 10`, `WebView2`, `yt-dlp`, and `FFmpeg`.

<p align="center">
  <img src="docs/screenshot.png" alt="PulseDL Dark Mode (English)" width="880" />
</p>

<details>
<summary>Light Mode &amp; Multi-Language Preview (Türkçe)</summary>
<p align="center">
  <img src="docs/screenshot-light.png" alt="PulseDL Light Mode (Turkish)" width="880" />
</p>
</details>

---

## Key Features

- **MP4 Video & MP3 Audio**:
  - **MP4 Quality Options**: Best Available, 4K (`2160p`), 2K (`1440p`), Full HD (`1080p`), HD (`720p`), SD (`480p`), Low (`360p`) with smart H.264/MP4 stream selection and FFmpeg muxing.
  - **MP3 Audio Bitrates**: `320 kbps`, `256 kbps`, `192 kbps`, `128 kbps` with automatic metadata tags and cover thumbnail embedding.
- **10 Languages Built-In** *(Default: **English**)*:
  - English (`en`), Türkçe (`tr`), Español (`es`), Português (`pt`), Italiano (`it`), Deutsch (`de`), Français (`fr`), 中文 (`zh`), 日本語 (`ja`), 한국어 (`ko`).
- **Rich Desktop Experience**:
  - Dark & Light themes with instant switching.
  - Live URL platform detection & media preview card (thumbnail, title, channel, duration, playlist toggle).
  - Concurrent download queue (`1–4` simultaneous downloads) with real-time progress bar, speed, ETA, cancel, retry, and reveal-in-folder actions.
  - Native Windows folder picker & clipboard paste support.
  - Built-in **Engine Manager** to install or update `yt-dlp` and `FFmpeg` directly from official releases if not already present.

---

## Supported Languages

| Code | Language | Native Name |
| :--- | :--- | :--- |
| `en` | English *(Default)* | English |
| `tr` | Turkish | Türkçe |
| `es` | Spanish | Español |
| `pt` | Portuguese | Português |
| `it` | Italian | Italiano |
| `de` | German | Deutsch |
| `fr` | French | Français |
| `zh` | Chinese (Simplified) | 中文 |
| `ja` | Japanese | 日本語 |
| `ko` | Korean | 한국어 |

---

## Project Structure

```text
├── PulseDL.slnx
├── docs/
│   ├── screenshot.png
│   └── screenshot-light.png
├── src/
│   ├── PulseDL.Core/          # Core models, yt-dlp/FFmpeg engine manager, queue & parsers
│   └── PulseDL.App/           # WPF + WebView2 desktop shell & embedded modern HTML/CSS/JS UI
└── tests/
    ├── PulseDL.Tests/         # xUnit unit test suite
    ├── PulseDL.TestRunner/    # In-process console runner for xUnit tests
    └── verify-i18n.mjs        # Verifies completeness of all 10 language dictionaries & HTML bindings
```

---

## Build & Run From Source

### Prerequisites
- [.NET 10 SDK](https://dotnet.microsoft.com/download) (Windows x64)
- Microsoft Edge WebView2 Runtime (pre-installed on Windows 10/11)
- [Node.js](https://nodejs.org/) (optional, for `verify-i18n.mjs`)

### Build & Run Tests

```powershell
dotnet restore PulseDL.slnx
dotnet build PulseDL.slnx -c Release
dotnet run --project tests/PulseDL.TestRunner/PulseDL.TestRunner.csproj -c Release
node tests/verify-i18n.mjs
```

### Compile Self-Contained End-User Executable (`.exe`)

```powershell
dotnet publish src/PulseDL.App/PulseDL.App.csproj -c Release -r win-x64 --self-contained true `
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true `
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -p:DebugSymbols=false -o dist
```

The compiled executable is created at `dist/PulseDL.exe`. Place `yt-dlp.exe` and `ffmpeg.exe` in `dist/bin/` for offline engine availability, or click **Install Engines** inside the app on first launch to automatically download them into `%LocalAppData%\PulseDL\bin`.
