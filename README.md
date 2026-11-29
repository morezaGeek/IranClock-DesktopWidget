# IranClock&DesktopWidget

A lightweight, native Windows 11 desktop widget & taskbar clock displaying live **Tehran Time (`IRST · UTC+3:30`)**, **Jalali (Shamsi) Date** in crisp English typography, and **Current + 5-Day Weather Forecast** — with a built-in Windows Installer and automatic GitHub self-updater.

## Highlights

- **Hero Tehran Clock & Shamsi Date:** Accurate `Iran Standard Time` (`Asia/Tehran`) and `PersianCalendar` (`Sunday, 8 Azar 1405` + `1405 / 09 / 08` + Gregorian date).
- **2-Line Windows Taskbar / System Tray Clock:**
  - **Next to Sound & Network (`OverClock`):** Covers the native Windows clock slot cleanly so other tray icons never overlap it.
  - **Left of Tray Icons (`Auto-Follow`):** Tracks `TrayNotifyWnd` geometry automatically as tray apps open or close.
  - **Left-Click Integration:** Clicking the 2-line Tray Clock toggles Windows 11's native **Notification Center & Calendar** (`Win + N`), right-click opens widget controls, middle-click brings up the desktop card.
- **Show Weather Toggle & Global City Picker:** Toggle the weather forecast card on/off anytime. Defaults to **Tehran, Iran**, with 30 built-in cities plus live worldwide city search (Open-Meteo).
- **Theme Studio:** 8 curated themes (`Obsidian`, `Amethyst`, `Emerald`, `Warm Amber`, `Rose Velvet`, `Frosted Light`, `Nordic Slate`, `Clear Glass`), live Glass Opacity slider (`45%–100%`), and custom Accent Color chips.
- **Near-Zero Idle CPU (`~0.02%`):** Minute-boundary aligned timer when seconds are hidden, `BitmapCache` shadow isolation, and zero background polling when weather is collapsed.
- **Task Manager & Auto-Boot:** Always listed cleanly under **Task Manager → Apps**, with 1-click **Start Automatically with Windows**.
- **Built-in GitHub Auto-Updater:** Checks `releases/latest`, displays an **`Update Available`** banner right on the widget, verifies `SHA256SUMS.txt`, silently updates via `IranClockDesktopWidgetSetup.exe`, and relaunches automatically.

## Download & Install

1. Download **`IranClockDesktopWidgetSetup.exe`** from the [Latest Release](https://github.com/morezaGeek/IranClock-DesktopWidget/releases/latest).
2. Run `IranClockDesktopWidgetSetup.exe` (installs per-user to `%LOCALAPPDATA%\Programs\IranClockDesktopWidget`, registers Start Menu & Windows Installed Apps uninstaller, and optionally enables Auto-Boot).

> Requires Windows 10/11 (x64) and .NET 10 Desktop Runtime.

## Releasing a New Version

Version numbers are controlled from the single `VERSION` file:

### Option A — 1-Command Local Publish (`gh` CLI)
```powershell
.\scripts\publish-release.ps1 -NewVersion 1.2.0
```
This builds `IranClockDesktopWidgetSetup.exe`, bumps `VERSION`, commits & tags `v1.2.0`, pushes to GitHub, and creates the GitHub Release with `SHA256SUMS.txt`.

### Option B — Automated GitHub Actions CI/CD
A ready-to-use workflow is included in `scripts/release.workflow.yml`. Copy it to `.github/workflows/release.yml` (requires the GitHub `workflow` token scope: `gh auth refresh -s workflow`), and any push updating `VERSION` will build and publish the release automatically on `windows-latest`.

Existing widgets automatically detect the new release and show the **`Update Available`** button.
