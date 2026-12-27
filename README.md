# Vala DPS Meter

A modern, high-performance **DPS meter and combat analyzer built specifically for Origin Aion (Aion 4.6)** — packaged as a single portable executable with real-time overlays, permanent session history, interactive charts, skill timelines, and built-in auto-updates.

---

## Features

### Overlay & Display Modes
- **Single Portable Executable (`Vala DPS.exe`)**: No external runtime required, automatic network module setup/patching, and full **multi-client support** with per-character isolation.
- **Transparent HUD Mode**: Persistent minimal overlay with class-colored bars in PvE (Plate blue, Mage purple, Scout green, Priest yellow/brown), team-colored bars in PvP (Allies green / Enemies blue), quick toolbar icons (Follow Fight, Training Dummy, Saved Sessions, Loot, Copy, Reset), styled **Fights / Bosses** dropdown, centered middle row for Boss Timers or PvP/Duel scores, multi-client picker, **Minimize**, **Close**, **Click-Through**, and **Lock Position**.
- **Boss Enrage & Kill ETA Timers**: Live `Enraged in` countdown for Aion 4.6 bosses and real-time `Killing in` ETA computed from current group DPS, displayed in both Transparent HUD and Normal mode (with green coloring when ahead of enrage or when the boss has no timed enrage).
- **Live Target HP Bar**: Displays your current target's HP percentage in real time (remains full in Session mode and updates dynamically when locked onto a boss or target).
- **PvE Boss Auto-Lock (Session Mode)**: Automatically locks onto a boss on first hit (showing the boss's name, HP, and timers), switches cleanly between bosses, and returns to the full dungeon session DPS once the boss dies (while respecting manual target locks).
- **Training Dummy Mode**: Dedicated **1 / 3 / 5-minute** solo DPS parse mode with inline **Save** and **Discard** buttons directly on the finished banner (saving the full parse with skills, timeline, and chart to Saved Sessions).
- **Duel Sessions**: Automatically groups consecutive rematches against the same opponent into a single dedicated session with live W/L score, K/D tracking, per-duel fights, and bystander CC filtering.
- **Screenshot Friendly**: Automatically drops *Always on Top* when screenshot tools are active (Snipping Tool, ShareX, Lightshot, Greenshot, etc.).
- **Customizable UI**: Skins, UI scaling, opacity, hotkeys, and system tray controls.

### Combat Metrics & Alerts
- **Full Breakdown Tabs**: **Damage**, **Healing**, **Damage Taken**, **CC Applied**, **CC Taken**, and **Loot** (Kinah, XP, AP, and items with icons, rarity, and looter tracking — automatically resets per session/map while preserving archived session loot).
- **Arena & Battlefield Outcomes**: Automatic AP/GP-based **Win/Lose** detection for Dredgion, Kamar Battlefield, and retail Arenas of Harmony, Discipline, and Chaos, plus **`1ST` / `2ND` / `3RD` / `4TH`** placement badges for **Arena of Glory** (1st–2nd = Win, 3rd–4th = Lose).
- **Origin Skill Skins Support**: Up-to-date skill catalog including Origin Aion's custom skill skins (including Remove Shock skin support for accurate CC break tracking).
- **Quick Filtering**: Filter by scope (`Everyone`, `Party`, `Alliance`, `Self`), by **class**, or by **fight / boss**.
- **Automatic Fight Splitting**: Separates encounters within a session using active combat duration (excluding downtime) with strict filtering to prevent PvE mobs from polluting PvP fights and to keep multi-phase/teleporting bosses intact.
- **Team Kills Scoreboard**: Clickable `Allies - Enemies` badge opening a side-by-side scoreboard (`Your Team` vs `Enemy Team`) with class icons, kills, and deaths.
- **Configurable Alerts**: Instance enemies popup, **Godstone proc notifications** (Damage, Paralysis, Blind, Silence), and **Kill / AP toasts**.
- **Quick Export**: One-click formatted copy for in-game chat or Discord.

### Saved Sessions (Permanent History)
- **Search & Filtering**: Search by player, map, boss, or date, with filters for time range (`Today`, `7 days`, `30 days`), map (`Instances`, `Open World`, or specific map), `Win/Lose`, and **`All` / `PvP` / `PvE` / `Duel`**, displaying grouped fight/duel counts matching the dropdown.
- **Interactive Charts (DPS / HPS / DTPS / CC)**:
  - Zoom (scroll or drag), pan, smoothing modes (`Auto` / `Raw` / `3s` / `5s` / `10s`), automatic zero-DPS downtime trimming, and **Boss HP %** curve (ending cleanly on boss death).
  - **PvP Team Split**: Separate **Allies DPS** and **Enemies DPS** total curves enabled by default, plus separate color-coded **Deaths** and **Resurrections** toggles per team (defaulted off in PvP) with resurrector attribution (`ressed by <player>` for Priest skills and Resurrection Stones).
  - Hover crosshair & tooltip with exact per-second values, deaths, and resurrections.
- **Interactive Timelines (Per-Player & Full Fight)**:
  - Dedicated **All** tab (all skills) plus filtered **Damage**, **Healing**, **Damage Taken**, **CC Applied**, and **CC Taken** tabs.
  - Skill icons (including Auto Attack), color-coded outlines for **Crit / Parry / Dodge / Resist** with clickable percentage filters, **multi-target AoE** hit & heal details, and **consumables tracking** (`Items` filter pill for potions, serums, scrolls, and food).
  - **Exact Step-Line Player HP% Overlay**: Toggleable unsmoothed HP% step-line preserving sudden bursts and drops (plus live party/alliance HP% updates).
  - Optimized for **60 FPS** on long fights (10+ minutes) with zoom-based detail, navigable minimap, dark **horizontal scrollbar** for panning at max zoom, and resizable/maximizable window.
  - **Priority CC Tracking**: Ranks overlapping CCs (**Fear** Rank 0 purple → hard CCs blue → soft CCs green), showing overlapped CCs on the timeline without double-counting duration, suppressing duplicate generic status echoes, and closing Roots/CCs accurately on death, Healing Potion usage, Remove Shock, and party AoE dispels.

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
dotnet build ValaDps.sln -c Release

# Publish single-file self-contained executable into out\
.\build.bat
```
