# Esi's Roblox Manager

A Firefox extension that pops up **right inside your Roblox tab** so you can safely unequip a specific accessory ID from all of your saved editable outfits — without breaking body colors, scales, avatar type (`R6`/`R15`), outfit names, or layered clothing/accessory adjustment metadata (`meta`).

## Features

- **In-tab overlay on `roblox.com`**: Click the toolbar icon on any Roblox tab to open a floating side drawer with minimize (`−`) and hide (`×`) controls.
- **Read-only scan**: Shows the accessory thumbnail, name, and every matching outfit before anything is changed.
- **Most-worn items discovery**: If an ID matches 0 outfits, shows the most commonly worn items across your outfits so you can click the exact ID (no re-scan needed).
- **Backup & Restore**: Download a full JSON backup of all matched outfits and restore anytime.
- **Strict safety checks**: Preserves all other assets + `meta`, uses Roblox's `v4` outfit `FieldMask` (`assets` only) with `v3` fallback, and re-verifies every updated outfit.

## How to Load in Firefox

1. Open Firefox and make sure you're logged in to [roblox.com](https://www.roblox.com).
2. Go to `about:debugging#/runtime/this-firefox` in the address bar.
3. Click **Load Temporary Add-on…** and choose `manifest.json` from this folder.
4. Go to your Roblox tab and click the **Esi's Roblox Manager** toolbar icon (inside the puzzle piece menu if pinned).

## Safe Cleanup Workflow

1. Paste the accessory ID or full `roblox.com/catalog/...` link.
2. Click **Scan Outfits**.
3. Click **Download Backup (.json)**.
4. Click **Test on 1 Outfit First** and check that outfit in Roblox.
5. Click **Remove from Selected** to clean the rest.
