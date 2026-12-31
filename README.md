# Unitoy

**Unitoy** is a modular Windows 11 power-user utility suite inspired by Microsoft PowerToys, Flow Launcher, and OP Auto Clicker. It is built with **C# (.NET 10)** and **WinUI 3 (Windows App SDK)**, with a native Fluent look (Mica, rounded dialogs, System/Dark/Light theme) and **Khmer (default) / English** localization.

> Copyright © by agentech — Developed by agentos

## Tools

| Tool | Default Hotkey | Description |
| --- | --- | --- |
| **Color Picker** | `Win+Ctrl+Shift+P` | Pick any pixel on screen with a 5×5 magnifier loupe. Copy HEX / RGB / HSL / HSV / CMYK, with shade strip and recent colors. |
| **Image Resizer** | Explorer right-click | Batch resize/convert PNG, JPEG, WebP, BMP. Multi-image & folder input, drag-and-drop, and multi-size export (32×32 … 4K). |
| **Clipboard Manager** | `Win+Ctrl+Shift+V` | Searchable clipboard history with pinning; click an item to paste and close. |
| **UniLauncher** | `Alt+Space` | Fast launcher with real app/file/folder icons: apps, files/folders, calculator & unit conversion, `/` slash commands (`/google`, `/gpt`, `/gemini`, `/deepseek`, `/claude`, `/pplx`, `/grok`, `/tr`, `/tren`, `/yt`, `/wiki`, `/maps`, `/img`, `/reddit`, `/gh`, `/so`, `/npm`, `/nuget`, `/mdn`, `/cmd`, `/ps`, plus custom `/commands`), direct URLs, system commands, and Unitoy actions. |
| **AutoClicker (Macro)** | `F7` record · `F8` play | Record mouse movement and clicks, then replay. Uses normalized virtual-desktop coordinates, so it works at any Windows display scale (100%–200%) and across monitors. |
| **Force Delete** | `Ctrl+Shift+Delete` in Explorer | Deletes locked files/folders: finds the locking processes (Restart Manager), optionally closes them, then deletes permanently. Also available via `Shift` / `Ctrl+Shift` + right-click → *Force delete with Unitoy*. Only a small confirmation window is shown (the main window stays hidden). System folders and critical system processes are protected. |
| **Mouse Utilities** | `2× Left Ctrl` · `Win+Shift+H` · `Win+Alt+P` | Find My Mouse cursor spotlight, Mouse Highlighter click ripples (left/right colors), and full-screen Mouse Crosshairs via a click-through multi-monitor overlay. |
| **Quick Window Snap** | `Win+Ctrl+Alt+S` · `Arrows` · `1/2/3` · `C` | Snap the active window into halves, thirds, two-thirds, quarters, or centered focus layouts with DWM border compensation and a visual layout picker overlay. |
| **Hosts File Editor** | In-app tool | Visually search, filter, toggle, validate, and edit the Windows `hosts` file with automatic backups and on-demand UAC elevation when saving. |

Additional features: system tray host (minimize to tray), single-instance, optional run at Windows startup, and a Windows 11 File Explorer "Resize with Unitoy" context menu.

## Requirements

- Windows 10 (1809+) / Windows 11, **x64** or **ARM64**
- To build: [.NET 10 SDK](https://dotnet.microsoft.com/download), Windows SDK 10.0.19041+
- Optional for installers: [Inno Setup](https://jrsoftware.org/isinfo.php) (`scoop install inno-setup`)

## Download

Get installers and portable zips from the [Releases](../../releases) page:

- `Unitoy-Setup-<version>-win-x64.exe` / `Unitoy-Setup-<version>-win-arm64.exe`
- `Unitoy-<version>-win-x64.zip` / `Unitoy-<version>-win-arm64.zip` (portable)

## Build from source

```powershell
git clone https://github.com/agentosroza11-sketch/unitoy-window.git
cd unitoy-window

# Test + publish x64 & ARM64 + installers + portable zips -> dist/
.\build.ps1

# Examples
.\build.ps1 -Arch x64 -SkipInstaller
.\build.ps1 -Version 1.2.0 -SkipTests
.\build.ps1 -Clean
```

Run tests only:

```powershell
dotnet test tests\Unitoy.Tests\Unitoy.Tests.csproj
```

Run in development:

```powershell
dotnet run --project src\Unitoy.App\Unitoy.App.csproj   # platform defaults to your OS architecture
```

## Windows 11 Explorer extension (optional)

The classic right-click entry "Resize with Unitoy" is registered automatically on startup. For the modern Windows 11 context menu (App extensions), build and register the sparse package (run from an elevated PowerShell the first time so the dev certificate can be trusted):

```powershell
.\scripts\build-and-register-shell-extension.ps1
```

Requires `clang++` and the Windows SDK (`makeappx.exe`, `signtool.exe`).

## Project layout

```text
src/Unitoy.Core/            Settings, localization (km/en), services, Win32 interop
src/Unitoy.App/             WinUI 3 app (shell, pages, overlays, tray)
src/Unitoy.ShellExtension/  Native IExplorerCommand shell extension + sparse package manifest
tests/Unitoy.Tests/         xUnit tests
installer/Unitoy.iss        Inno Setup script (x64 / ARM64)
scripts/                    Helper scripts
build.ps1                   One-command build, test, publish, package
.github/workflows/          CI: test, build x64/ARM64, GitHub Release on v* tags
```

## CI / Releases

`.github/workflows/release.yml` runs tests, publishes self-contained x64 and ARM64 builds, creates installers and portable zips, and publishes them to a GitHub Release automatically on pushes to `main` (using `<Version>` from `src/Unitoy.App/Unitoy.App.csproj`), on `v*` tag pushes, or via manual workflow dispatch:

```powershell
git tag v1.7.0
git push origin v1.7.0
```

## License

Copyright © by agentech — Developed by agentos. All rights reserved unless a license file is added.
