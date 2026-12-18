# Esi's Roblox Manager (Windows Desktop App)

A lightweight, Bloxstrap-style Windows desktop app compiled directly to `EsisRobloxManager.exe` (no extra runtimes or installers needed — uses Windows' built-in .NET Framework).

## Features

- **Roblox Launcher**: Automatically detects **Bloxstrap**, **Fishstrap**, or standard **Roblox Player**, shows the version/path, launches Roblox with one click, and includes quick links to Home, Avatar Editor, Inventory, and your Backups folder.
- **Outfit Accessory Cleaner**: Scan all saved editable outfits (read-only), save a JSON backup, test on 1 outfit first, and safely remove a specific accessory ID with post-update verification.
- **Local Encrypted Account Storage**: Saves your `.ROBLOSECURITY` cookie locally using Windows DPAPI (`%APPDATA%\EsisRobloxManager\session.dat`). Never sent anywhere except `roblox.com`.
- **Activity Log**: Timestamped log with one-click Copy Log.

## Run

Double-click `EsisRobloxManager.exe` inside this folder.

## Rebuild from Source

Double-click `build.bat` — it compiles `RobloxClient.cs` and `Program.cs` using Windows' built-in `csc.exe` with `assets\app.ico`.
