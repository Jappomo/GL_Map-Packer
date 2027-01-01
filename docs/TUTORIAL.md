# GL Map Packer tutorial

A short guide to each tab: what it does and how to use it. Nothing to install, just run `GLMapPacker.exe`.

- [The basics](#the-basics)
- [Pack](#pack) · [Unpack](#unpack) · [Convert](#convert) · [Atlas](#atlas) · [Mesh: Merge](#merge) · [Mesh: Transfer](#transfer) · [Mesh: Optimize](#optimize)
- [Validator](#validator) · [Utility](#utility) · [Renamer](#renamer) · [Batch](#batch) · [Injector](#injector)
- [Settings](#settings) · [A worked example](#a-worked-example)

---

## The basics

Tabs run across the top. On the right, **?** opens this guide and the gear opens [Settings](#settings) (themes and your defaults).

Every preview works the same way:

| Action | How |
|---|---|
| Load | Drag a file onto the preview, or click **Load** |
| Zoom / pan | Mouse wheel / drag |
| Fit | Double-click, or press **Fit** |
| View one channel | Click **R**, **G**, **B**, **A** (top-right); **RGB** resets |
| Before / after | Drag the white divider (Convert, Utility) |

Saved files and errors show briefly at the bottom of the window.

---

## Pack

![Pack tab](images/pack.png)

Combine grayscale maps into the channels of one texture (for example AO + Roughness + Metallic into an ORM).

Drop a map on each channel slot (R, G, B, A), pick a **Preset** (Unreal ORM, Unity mask, glTF) or set each channel by hand, then **Pack now** and **Save packed map**.

## Unpack

Load a packed texture and it splits into its R, G, B and A channels. Save them all, or just the ones you need.

## Convert

![Convert](images/convert-normal-to-height.png)

Pick a **Mode**, load the source map, adjust the sliders with the live before/after preview, then **Save result**. Modes:

- **Normal → Height**, **Height → Normal**, **Height → Ambient Occlusion**
- **Base Color → Normal** (estimated from the image detail) and **Base Color → Luminance**
- **Normal → Ambient Occlusion**

Everything runs in float32 with 16-bit PNG in and out. For **Normal → Height** on a tiling texture leave it on *Tileable*; for a baked model, switch to *Mesh-aware* and load the low-poly OBJ so heights meet across UV seams.

## Atlas

![Atlas tab](images/atlas.png)

Pack several materials into one sheet per map type.

Drop texture sets into the **Layer Stack**, give each a size, drag to reorder, then **Export atlas**. You get one atlas per map type (Albedo, Normal, packed ORM, …) and a `_layout.json` with each material's UV offset.

## Merge

![Merge](images/merge.png)

In the **Mesh** tab, set **Operation** to **Merge materials**.

Combine several of a model's materials into **one** texture set, using the UVs to decide which material owns each texel. For a model that has one UV channel but several materials (so it needs several textures), this bakes it down so it draws in one pass. Reads OBJ and glTF/GLB.

1. Drop the model. Its materials are listed and their textures are filled in from the model file where possible.
2. Click a material (it highlights) and drag any missing maps into its **Albedo / Normal / Roughness / Metallic / AO / Height** slots.
3. Tick the materials to combine. The **UV preview** tints each one and warns in red if two of them overlap (the higher one in the list wins there).
4. Set the resolution and **Padding** (*Normal* leaves a black background, *Infinite* fills the gaps), choose to export the **textures**, the **model**, or both, and press **Combine and export**.

## Transfer

![Transfer](images/transfer.png)

In the **Mesh** tab, set **Operation** to **Transfer textures** to move textures from one model to another with different UVs or topology: a new unwrap, a retopologised mesh, a LOD.

1. **Source**: drop the model with the textures. A GLB brings its own; for an OBJ, drop the textures on the slots.
2. **Destination**: drop the model that receives them. It needs UVs.
3. Press **Transfer**, look through the maps in **Result**, then **Export**. You get the textures, plus the destination model wearing them.

Both models must be in the same place and pose. If only the units or position differ, use **Fit to source**. Red areas in the preview found no source surface nearby: raise **Search distance**. Normal maps are converted to the new UVs, not just copied; set **OpenGL / DirectX** to match yours.

## Optimize

![Optimize](images/optimize.png)

In the **Mesh** tab, set **Operation** to **Optimize textures** to make a GLB smaller by shrinking the textures inside it. It suits web pages and games that load GLB files directly. Unreal and Unity compress textures on import, so they rarely need it.

1. Drop a GLB or glTF. Every texture inside is listed with its size now and after.
2. Pick a **Maximum size** and a **Format**. Color maps and normal maps or masks have their own **JPEG quality**. Textures with transparency stay PNG.
3. Click a texture to compare before and after. Untick the ones to leave alone.
4. Press **Export GLB**. It writes `<name>_Optimized.glb` next to the original, which is never changed.

Only the textures change. Geometry, materials, rigs, animations and names stay as they are. A smaller format makes the file smaller; only a smaller **size** also lowers the video memory it needs. WebP and KTX2 textures are kept as they are.

For loose texture files, use [Batch](#batch).

## Validator

![Validator](images/validator.png)

Load a PBR set and it marks every texel that breaks the rules (albedo range, metal reflectance, roughness). Press **Auto-correct** to fix them and save `_fixed` maps. Tune the ranges in [Settings](#settings).

## Utility

![Utility tab](images/utility.png)

Quick single-image edits. **Adjust**: flip the green channel (OpenGL ↔ DirectX normals), flip, invert. **Edit size**: tile, resize, upscale ×2/×4 (Lanczos or smooth), fill alpha. Load, apply, **Save result**.

## Renamer

![Renamer tab](images/renamer.png)

Rename a whole folder: search and replace, add a prefix or suffix, number them. The list previews every new name before you apply.

## Batch

![Batch tab](images/batch.png)

Point at a folder, build a stack of steps (pack, convert, flip, resize, PBR fix, rename), and run them over every file, with a live preview of what it writes. Save stacks as `.glbatch` and reuse them. See [the example](#a-worked-example) below.

## Injector

![Injector tab](images/injector.png)

Send a finished material straight into **Maya** or **Blender**. Drop the maps, press **Export preset**, then run the importer in your DCC (set it up once in Settings → Injector). For both you can tick **Import as ORM** to pack AO, Roughness and Metallic into one texture on export, or load an ORM you already have. In Maya the ORM drives OpenPBR (base weight, specular roughness, base metalness) or USD Preview Surface (occlusion, roughness, metallic).

## Settings

![Settings](images/settings.png)

The gear, top right. Six themes and interface scaling, your default formats and **map suffixes** (used across Batch, Atlas, Convert, Merge and the Injector), Validator ranges, file handling, and the Maya/Blender importer setup.

---

## Studio setup

![Custom maps](images/custom-maps.png)

For masks or shader maps of your own, open **Settings > Naming > Custom maps**, give each one a name and its suffixes, and say whether it holds a mask or color. The Injector, Atlas, Merge and Transfer then sort those files like any other map.

To share one setup with a team, lock options for artists or add your own engine to the Injector, see [Studio setup](STUDIO.md).

## A worked example

**Turn a folder of raw maps into game-ready ORM textures, resized to 2K.**

1. Open **Batch** and set the **Source folder**.
2. Add two steps: **Pack channels** (AO → R, Roughness → G, Metallic → B, output `_ORM`) and **Resize** (longest side 2048, only shrink).
3. Check the **Preview** list: each material shows `… → T_Name_ORM.png · Pack → Resize`.
4. Set **Export** to PNG, **Save to** a subfolder, keep the sources, then **Run batch**.

Every material in the folder is packed and resized in one pass, and the originals are left untouched.
