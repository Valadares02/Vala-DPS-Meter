# Vala DPS Meter

A modern, high-performance **DPS meter and combat analyzer built specifically for Origin Aion (Aion 4.6)** — packaged as a single portable executable with real-time overlays, permanent session history, interactive charts, skill timelines, and built-in auto-updates.

---

## Features

### Overlay & Display Modes
- **Single Portable Executable (`Vala DPS.exe`)**: No external runtime required, automatic network module setup/patching, and full **multi-client support** with per-character isolation.
- **Transparent HUD Mode**: One-click minimal overlay sized for 6 players by default with preserved header, class-colored bars in PvE (Plate blue, Mage purple, Scout green, Priest yellow/brown), team-colored bars in PvP (Allies green / Enemies blue), quick copy button, **Click-Through**, and **Lock Position**.
- **Live Target HP Bar**: Displays your current target's HP percentage in real time.
- **PvE Boss Auto-Lock (Session Mode)**: Automatically locks onto a boss on first hit (showing the boss's name and HP) and switches back to the full dungeon session DPS once the boss dies (while respecting manual target locks).
- **Training Dummy Mode**: Dedicated **1 / 3 / 5-minute** solo DPS parse mode.
- **Screenshot Friendly**: Automatically drops *Always on Top* when screenshot tools are active (Snipping Tool, ShareX, Lightshot, Greenshot, etc.).
- **Customizable UI**: Skins, UI scaling, opacity, hotkeys, and system tray controls.

### Combat Metrics & Alerts
- **Full Breakdown Tabs**: **Damage**, **Healing**, **Damage Taken**, **CC Applied**, **CC Taken**, and **Loot** (Kinah, XP, AP, and items with icons, rarity, and looter tracking).
- **Quick Filtering**: Filter by scope (`Everyone`, `Party`, `Alliance`, `Self`) and by **class**.
- **Automatic Fight Splitting**: Separates encounters within a session using active combat duration (excluding downtime) with strict filtering to prevent PvE mobs from polluting PvP fights.
- **Team Kills Scoreboard**: Clickable `Allies - Enemies` badge opening a side-by-side scoreboard (`Your Team` vs `Enemy Team`) with class icons, kills, and deaths.
- **Configurable Alerts**: Instance enemies popup, **Godstone proc notifications** (Damage, Paralysis, Blind, Silence), and **Kill / AP toasts**.
- **Quick Export**: One-click formatted copy for in-game chat or Discord.

### Saved Sessions (Permanent History)
- **Search & Filtering**: Search by player, map, boss, or date, with filters for time range (`Today`, `7 days`, `30 days`), map (`Instances`, `Open World`, or specific map), `Win/Lose`, and `PvP/PvE`.
- **Interactive Charts (DPS / HPS / DTPS / CC)**:
  - Zoom (scroll or drag), pan, smoothing modes (`Auto` / `Raw` / `3s` / `5s` / `10s`), automatic zero-DPS downtime trimming, and **Boss HP %** curve.
  - **PvP Team Split**: Separate **Allies DPS** and **Enemies DPS** total curves enabled by default, plus separate color-coded **Deaths** and **Resurrections** toggles per team with resurrector attribution (`ressed by <player>` for Priest skills and Resurrection Stones).
  - Hover crosshair & tooltip with exact per-second values, deaths, and resurrections.
- **Interactive Timelines (Per-Player & Full Fight)**:
  - Dedicated **All** tab (all skills) plus filtered **Damage**, **Healing**, **Damage Taken**, **CC Applied**, and **CC Taken** tabs.
  - Skill icons (including Auto Attack), color-coded outlines for **Crit / Parry / Dodge / Resist** with clickable percentage filters, **multi-target AoE** hit & heal details, and an optional **player HP wave** overlay.
  - Optimized for **60 FPS** on long fights (10+ minutes) with zoom-based detail, navigable minimap, and resizable/maximizable window.
  - Accurate CC duration tracking (properly closing Roots/CCs on death, Healing Potion usage, and party AoE dispels).

### Built-In Auto-Updater
- **Automatic Updates via GitHub Releases**: Checks for new releases on startup, periodically in the background, or manually via the system tray menu / About dialog.
- Displays release notes and live download progress, verifies file integrity before applying, and restarts automatically with **atomic rollback protection** — keeping all settings and Saved Sessions intact.

---

## Getting Started

1. Download the latest `Vala DPS.exe` from the **[Releases](https://github.com/Valadares02/Vala-dps-meter/releases/latest)** page.
2. Place it in a regular folder (e.g. Desktop or Documents — avoid `C:\Program Files` so auto-updates can write cleanly).
3. Run `Vala DPS.exe` and follow the quick first-time setup prompt to link your Origin Aion client folder.

---

## Building from Source

Requires the **.NET 9 SDK** on **Windows x64**.

```powershell
# Standard build
dotnet build OriginDps.sln -c Release

# Publish single-file self-contained executable into out\
.\build.bat
```
