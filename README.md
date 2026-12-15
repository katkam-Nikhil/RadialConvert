# RadialConvert

A fast, lightweight radial file converter that works directly inside **Windows File Explorer**.

## Features

- **Radial Overlay directly over File Explorer**: Select any file or folder in File Explorer and press `Ctrl+Shift+C` (or right-click -> **Convert with RadialConvert**). The radial wheel opens centered on your selected file.
- **Center Hub**:
  - Category-aware icon badge (Document, Image, Archive, Data, Audio, Video, Folder)
  - File name, `EXT · Category` subtitle, and file size
  - `Fast` | `Bal` | `HQ` quality/compression preset toggle (also selectable with keys `1`, `2`, `3`)
  - Close (`×`) button (or `Esc` / click outside)
- **Context-Aware Target Formats**:
  - **Markdown (`.md`)**: `HTML`, `TXT`, `PDF`, `ZIP`, `TAR.ZST`
  - **Text / Log / Code**: `MD`, `HTML`, `PDF`, `TXT`, `ZIP`, `TAR.ZST`
  - **HTML / DOCX**: `PDF`, `MD`, `HTML`, `TXT`, `ZIP`
  - **Structured Data (`.json`, `.yaml`, `.csv`, `.xml`)**: cross-convert between `JSON`, `YAML`, `CSV`, `XML`, `HTML`, `PDF`, `ZIP`
  - **Images (`.png`, `.jpg`, `.bmp`, `.gif`, `.tiff`, `.ico`, `.webp`)**: `PNG`, `JPG`, `BMP`, `ICO` (multi-size Windows icon), `PDF`, `ZIP`
  - **Archives (`.zip`, `.tar`, `.tar.gz`, `.tar.zst`, `.tar.bz2`, `.tar.xz`)**: `EXTRACT` (folder), `ZIP`, `TAR.ZST`, `TAR.GZ`, `TAR`
  - **Folders & Multi-File Selections**: batch image conversion or `ZIP`, `TAR.ZST`, `TAR.GZ`, `TAR`
  - **Audio / Video** (when `ffmpeg.exe` is installed): `MP3`, `WAV`, `FLAC`, `M4A`, `OGG`, `MP4`, `WEBM`, `GIF`
- **System Tray & Drop Zone**: Runs quietly in the Windows system tray with configurable hotkey (`Ctrl+Shift+C`, `Alt+X`, `Ctrl+Alt+C`), Explorer right-click menu toggle, startup toggle, and a drag-and-drop window.

## Install & Run

1. Run `Install-RadialConvert.ps1` (right-click -> **Run with PowerShell**, or from PowerShell):
   ```powershell
   powershell -ExecutionPolicy Bypass -File ".\Install-RadialConvert.ps1"
   ```
   This installs `RadialConvert.exe` to `%LOCALAPPDATA%\RadialConvert\`, adds **Convert with RadialConvert** to the Windows File Explorer right-click menu, creates a Start Menu shortcut, and launches the app in your system tray.
2. Or run `dist\RadialConvert.exe` directly as a portable executable.

## Rebuild from Source

```powershell
powershell -ExecutionPolicy Bypass -File ".\build.ps1"
```
