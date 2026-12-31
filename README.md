# IranClock&DesktopWidget

[![Release](https://img.shields.io/github/v/release/morezaGeek/IranClock-DesktopWidget?style=flat-square&color=38BDF8)](https://github.com/morezaGeek/IranClock-DesktopWidget/releases/latest)
[![Platform](https://img.shields.io/badge/Platform-Windows%2010%20%2F%2011-0EA5E9?style=flat-square)](https://github.com/morezaGeek/IranClock-DesktopWidget)
[![.NET](https://img.shields.io/badge/.NET-10.0-512BD4?style=flat-square)](https://dotnet.microsoft.com/download/dotnet/10.0)
[![License](https://img.shields.io/badge/License-MIT-10B981?style=flat-square)](LICENSE)

A lightweight, native Windows 11 desktop widget & taskbar clock displaying live **Tehran Time (`IRST · UTC+3:30`)**, **Jalali (Shamsi) Date** in crisp English typography (**Roboto** default + font selector), **Current + Collapsible 5-Day Weather Forecast**, and a **Live CPU & GPU System Monitor** — complete with a single-file Windows Installer and hourly GitHub self-updater.

<p align="center">
  <img src="docs/screenshots/desktop-overview.png" alt="IranClock&DesktopWidget on Windows 11 Desktop and 2-Line Taskbar Clock" width="90%" />
</p>

---

## Visual Tour

### Theme Studio (12 Curated Themes + High-Contrast Accents)

<p align="center">
  <img src="docs/screenshots/theme-gallery.png" alt="IranClock&DesktopWidget 12-Theme Studio Showcase" width="94%" />
</p>

| Obsidian Glass | Arctic Ice + Forest Emerald | Settings & 12-Theme Studio |
| :---: | :---: | :---: |
| <img src="docs/screenshots/theme-obsidian.png" alt="Obsidian Theme" width="250" /> | <img src="docs/screenshots/theme-frosted-light.png" alt="Arctic Ice + Forest Emerald" width="250" /> | <img src="docs/screenshots/settings-studio.png" alt="Settings & 12-Theme Studio" width="250" /> |

### Compact Mode, Built-in Auto-Updater & Installer

| Compact Mode (`Show Weather` Toggle) | Auto-Update Banner | Windows Installer |
| :---: | :---: | :---: |
| <img src="docs/screenshots/widget-compact.png" alt="Compact Clock Widget" width="250" /> | <img src="docs/screenshots/auto-update-banner.png" alt="Update Available Banner" width="250" /> | <img src="docs/screenshots/installer.png" alt="Windows Installer" width="260" /> |

---

## Highlights

- **Hero Tehran Clock & Shamsi Date:** Accurate `Iran Standard Time` (`Asia/Tehran`) and `PersianCalendar` (`Sunday, 8 Azar 1405` + `1405 / 09 / 08` + Gregorian date).
- **Live CPU & GPU System Monitor (+ Optional Laptop Power Input):** Dual compact telemetry cards displaying **CPU & GPU Usage %** (with color-coded load bars), **Live Clock Speed**, **Temperature (°C)**, and **Power Draw (W)** + total package wattage — using ultra-low-overhead native PDH + NVML APIs, an optional **Laptop Power Input** strip (off by default; shows live battery charge `+W` / discharge `-W` & AC status via zero-admin native Windows Battery IOCTL), plus 1-time **Zero-UAC Elevated Auto-Start** (Windows Task Scheduler `HighestAvailable`) so live CPU Package Temp via `LibreHardwareMonitorLib` / PawnIO starts automatically on every boot without prompting for Admin again.
- **2-Line / 3-Line Windows Taskbar Clock (Shamsi + Gregorian):**
  - **Flexible Date Layouts:** Show Shamsi only (`1405/10/04` or `4 Dey 1405`), **3-Line Shamsi + Gregorian** (`1405/10/04` + `2026/12/25` or `4 Dey 1405` + `Dec 25, 2026`), or **2-Line Compact Both** (`4 Dey · Dec 25`) — all fitting neatly in the native clock slot.
  - **Next to Sound & Network (`OverClock`):** Covers the native Windows clock slot cleanly so other tray icons never overlap it.
  - **Left of Tray Icons (`Auto-Follow`):** Tracks `TrayNotifyWnd` geometry automatically as tray apps open or close.
  - **Left-Click Integration:** Clicking the Tray Clock toggles Windows 11's native **Notification Center & Calendar** (`Win + N`), right-click opens widget controls, middle-click brings up the desktop card.
- **Collapsible 5-Day Forecast & Global City Picker:** Toggle the weather panel on/off or fold the 5-day forecast into a compact single-line summary (`Sat–Wed · -4° / 8°`). Defaults to **Tehran, Iran**, with 30 built-in cities plus live worldwide city search (Open-Meteo).
- **12-Theme Studio, Contrast & Font Picker:** 12 genuinely distinct themes across **3 mood families** — **Dark & Glass** (`Obsidian`, `Graphite`, `Deep Ocean`, `Clear Glass`), **Rich Colored** (`Forest Pine`, `Royal Plum`, `Copper`, `Velvet Wine`), and **Light & Pastel** (`Arctic Ice`, `Warm Paper`, `Sage Mist`, `Soft Lilac`) — plus live Glass Opacity slider (`45%–100%`), 8 WCAG-calibrated **Accent Colors** (including deep Forest Emerald & Deep Teal with separate dark/light shades), **Text Contrast (`Default` / `Strong`)**, and **Font Selector** (defaults to **`Roboto`**).
- **Ultra-Low CPU Footprint (`~0.02%–0.15%`):** Minute-boundary aligned timer when seconds are hidden, `BitmapCache` shadow isolation, and zero-exception native telemetry polling.
- **Task Manager & Auto-Boot:** Always listed cleanly under **Task Manager → Apps**, with 1-click **Start Automatically with Windows**.
- **Built-in Hourly GitHub Auto-Updater:** Checks `releases/latest` at startup and automatically **every 1 hour**, displays a clickable **`Update Available`** banner directly on the main widget card, verifies `SHA256SUMS.txt`, silently updates via `IranClockDesktopWidgetSetup.exe`, and relaunches automatically.

## Download & Install

1. Download **`IranClockDesktopWidgetSetup.exe`** from the [Latest Release](https://github.com/morezaGeek/IranClock-DesktopWidget/releases/latest).
2. Run `IranClockDesktopWidgetSetup.exe` (installs per-user to `%LOCALAPPDATA%\Programs\IranClockDesktopWidget`, registers Start Menu & Windows Installed Apps uninstaller, and optionally enables Auto-Boot).

> Requires Windows 10/11 (x64) and .NET 10 Desktop Runtime.

## Releasing a New Version

Version numbers are controlled from the single `VERSION` file:

### Option A — 1-Command Local Publish (`gh` CLI)
```powershell
.\scripts\publish-release.ps1 -NewVersion 1.4.0
```
This builds `IranClockDesktopWidgetSetup.exe`, bumps `VERSION`, commits & tags `v1.4.0`, pushes to GitHub, and creates the GitHub Release with `SHA256SUMS.txt`.

### Option B — Automated GitHub Actions CI/CD
A ready-to-use workflow is included in `scripts/release.workflow.yml`. Copy it to `.github/workflows/release.yml` (requires the GitHub `workflow` token scope: `gh auth refresh -s workflow`), and any push updating `VERSION` will build and publish the release automatically on `windows-latest`.

Existing widgets automatically detect the new release and show the **`Update Available`** button.
