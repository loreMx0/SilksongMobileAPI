# Touch Button Skins

A BepInEx plugin for **Hollow Knight: Silksong (mobile port)** that replaces
the touch-control buttons with custom PNGs. Drop your art in, name it
correctly, and the mod handles the rest — **including automatic resizing** so
you never have to match pixel dimensions by hand.

![u](libs/preview.jpg)

---

## Table of contents

- [What it does](#what-it-does)
- [Install](#install)
- [Folder layout](#folder-layout)
- [Making your own skin — 10-minute quickstart](#making-your-own-skin--10-minute-quickstart)
- [Auto-resize: how it works](#auto-resize-how-it-works)
- [Config reference](#config-reference)
- [Included buttons](#included-buttons)
- [Optional: skinning HUD elements](#optional-skinning-hud-elements)
- [Batch resize with the Python helper](#batch-resize-with-the-python-helper)
- [Troubleshooting](#troubleshooting)
- [Building from source](#building-from-source)
- [Credits / license](#credits--license)

---

## What it does

The mobile port has a small set of on-screen buttons (jump, attack, dash…).
This mod discovers those `SpriteRenderer`s at runtime, dumps a copy of the
vanilla art as PNG, and lets you replace each one by dropping a same-named
PNG into a skin folder.

**No pixel-perfect dimensions required.** If your PNG is a different size,
the mod resizes it to match the original before applying it. Aspect ratio is
preserved by default; you can opt into stretching.

---

## Install

1. Make sure **BepInEx 5** is installed.
2. Drop `TouchButtonSkins.dll` into:
   ```
   BepInEx/plugins/
   ```
3. Launch the game once. The mod creates:
   ```
   BepInEx/plugins/TouchButtonSkins/
   └── skins/
       └── _originals/        ← the vanilla buttons, dumped as PNGs
   ```
4. Open `_originals/` — you'll see one PNG per button. These are the files
   you'll base your custom skin on.

The config file appears at:
```
BepInEx/config/com.btw.tribetower.touchbuttonskins.cfg
```

---

## Folder layout

```
BepInEx/plugins/TouchButtonSkins/
├── TouchButtonSkins.dll
└── skins/
    ├── _originals/                       ← vanilla dumps (auto-generated)
    │   ├── Attack_Action3_Button.png
    │   ├── Dash_RightTrigger_Button.png
    │   ├── Jump_Action1_Button.png
    │   └── ...
    ├── crimson/                          ← example skin
    │   ├── Attack_Action3_Button.png
    │   └── ...
    └── your_skin/                        ← your own
```

Active skin is chosen with `[General] ActiveSkin = your_skin` in the config.

---

## Making your own skin — 10-minute quickstart

### 1. Copy `_originals/` to your own folder

```
skins/_originals/*.png   →   skins/mytheme/
```

### 2. Paint over the copies

Open the PNGs in any image editor (Aseprite, Photoshop, GIMP, Krita,
Pixquare, Ibis Paint, Procreate…). Keep the **same file name**. The actual
file dimensions can be anything you want — the mod resizes them.

> **Trim transparent padding first.** If your source PNG has lots of empty
> space around the button (e.g. you exported a whole canvas), crop to the
> button itself. Otherwise the transparent padding is included in the resize
> and the visible button will look tiny. There's no auto-crop.

### 3. Point the mod at your folder

```ini
[General]
ActiveSkin = mytheme
```

Restart or reload. Done.

### 4. Tweak live

- Change `ActiveSkin` in the config → the mod re-applies on the next scan
  (default every 10 s).
- Toggle `AutoResize = false` if you'd rather have the PNG drawn at its
  native size.
- Toggle `PreserveAspect = false` to stretch instead of pad.

---

## Auto-resize: how it works

When the mod loads a PNG whose width or height doesn't match the original
sprite's visible rect, it scales the image before creating the `Sprite`:

| `PreserveAspect` | Behaviour |
|------------------|-----------|
| `true` (default) | Scale to fit inside the target, centre on a fully-transparent canvas. Same visible area as the original. |
| `false` | Stretch the PNG to fill the target rect exactly. |

Sampling is bilinear, so both up-scaling and down-scaling look clean for
button-sized art.

**Resizing to a smaller size is safe.** A 1024×1024 render will land
correctly on a 128×128 button.

**Resizing to a larger size is safe too.** A 32×32 icon upscales to 128×128
with smooth interpolation (no crisp pixel-art edges though — if you want
pixel-perfect, supply the art at the target size and set
`AutoResize = false`).

**Logging:** set `LogResize = true` to see each resize in `LogOutput.log`:

```
[Info :Touch Button Skins]   resized Attack_Action3_Button.png: 1024x1024 -> 128x128 (aspect preserved)
```

---

## Config reference

### `[General]`

| Key | Default | Description |
|-----|---------|-------------|
| `Enabled` | `true` | Master toggle. |
| `ActiveSkin` | `custom` | Folder under `skins/` to load PNGs from. |
| `DumpOriginals` | `true` | Save the game's sprites to `_originals/` on first sight. |
| `ReloadConfig` | `true` | Re-read the config file every scan. |
| `Rescan` | `true` | Periodically look for new targets (HUD elements load late). |
| `RescanIntervalSeconds` | `10` | Seconds between rescans. |
| **`AutoResize`** | **`true`** | **Resize custom PNGs to match the original's visible pixel size.** |
| **`PreserveAspect`** | **`true`** | **Keep aspect ratio when auto-resizing; `false` = stretch.** |
| **`LogResize`** | **`false`** | **Log each resize operation.** |


## Included buttons

The mod discovers these on the default `IncludeFilters`:

```
Attack_Action3_Button
Cast_Action2_Button
Dash_RightTrigger_Button
DreamNail_Action4_Button
Jump_Action1_Button
Options_Button
QuickCast_RightBumper_Button
QuickMap_LeftBumper_Button
Stick_Knob
Stick_Ring
SuperDash_LeftTrigger_Button
Taunt_RightStickButton_Button
View_Button
```

Every one of these is dumped into `_originals/` as a PNG the first time the
mod sees it. The dumped PNGs are the visible portion of the sprite, so you
can paint over them directly.

---



## Batch resize with the Python helper

The mod handles resizing at runtime. But if you have a big folder of PNGs
and want to pre-resize them (e.g. so `AutoResize` never has to fire), use
the bundled `resize_to_match.py`:

```bash
python resize_to_match.py <your_big_folder> _originals my_skin_resized
```

- `<your_big_folder>` — your un-resized art.
- `_originals` — the mod's dump of vanilla PNGs.
- `my_skin_resized` — output folder. Drop this in `skins/` and set
  `ActiveSkin = my_skin_resized`.

The script does the same thing the mod does at load: preserves aspect,
centres on a transparent canvas, writes the result at the exact original
size.

Requires `Pillow`:
```bash
pip install pillow
```

---

## Troubleshooting

**My skin isn't applied.**
- Check `[General] ActiveSkin` matches the folder name exactly (case-sensitive).
- Make sure the folder is at `BepInEx/plugins/TouchButtonSkins/skins/<name>/`.
- Look at `LogOutput.log` for `Skin '<name>': X applied, Y missing, Z failed.`
- `missing` means a PNG wasn't found for that button — check the name.

**My buttons look tiny / stretched / off-centre.**
- Most likely your PNG has transparent padding. Crop it to the button's
  bounds and try again.
- If you want the PNG drawn 1:1 regardless of size, set `AutoResize = false`.
- If you want your custom size to be the on-screen size, you'll need to
  adjust the button's `pixelsPerUnit` — that's not exposed in the config.
  The intended workflow is "same size as the original."



**`ActiveSkin` changed but nothing happened.**
The mod polls the config every `RescanIntervalSeconds` (default 10). Wait a
few seconds or restart the game.

**The mod never finds any targets.**
If you've edited `IncludeFilters` and broke it, reset to
`InControlManager`. The mod will warn in the log if nothing is discovered
after 30 seconds.

**New HUD element isn't skinned.**
Trigger a HUD refresh (open the inventory, take damage). The mod re-scans
every 10 s.

---

## Building from source

Required `libs/` DLLs (from your Silksong install / BepInEx folder):

```
libs/
├── BepInEx.dll
├── UnityEngine.dll
├── UnityEngine.CoreModule.dll
├── UnityEngine.AnimationModule.dll
├── UnityEngine.ImageConversionModule.dll
├── mscorlib.dll
├── System.dll
├── System.Core.dll
└── netstandard.dll
```

Then:

```bash
dotnet build -c Release
```

Output: `bin/Release/TouchButtonSkins.dll`. Drop into `BepInEx/plugins/`.

---
