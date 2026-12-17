# GL Map Packer tutorial

This guide walks through every tab. Each section is short: load something, change a few settings, save.

- [The basics](#the-basics)
- [Pack: build a channel-packed texture](#pack)
- [Unpack: split a texture into channels](#unpack)
- [Convert: normal, height and AO maps](#convert)
- [Atlas: pack materials into one texture atlas](#atlas)
- [Merge: combine a model's materials into one texture](#merge)
- [Validator: check and fix PBR maps](#validator)
- [Utility: flip and invert](#utility)
- [Renamer: batch-rename texture files](#renamer)
- [Batch: process a whole folder](#batch)
- [Injector: send a material to Maya or Blender](#injector)
- [Settings: themes and defaults](#settings)
- [Tips and shortcuts](#tips-and-shortcuts)

---

## The basics

Tabs run across the top. On the right, the **?** button opens this page and the gear opens [Settings](#settings), where you pick the theme and set your defaults; click the gear again (or any tab) to go back.

Every preview works the same way:

| Action | How |
|---|---|
| Load a file | Drag it onto the preview, or use the **Load** button |
| Zoom | Mouse wheel (zooms toward the cursor) |
| Pan | Drag while zoomed in |
| Back to full view | Double-click, or press **Fit** |
| Look at one channel | Click **R**, **G**, **B** or **A** in the top-right pill (**RGB** goes back) |
| Compare before and after | Drag the white divider (on Convert and Utility) |

The bottom-left corner of a preview shows the image size and zoom level. Messages such as "Saved…" or errors appear briefly at the bottom of the window and stay in the status bar.

---

## Pack

Combine separate grayscale maps into one texture, for example an Unreal **ORM** map (R = AO, G = Roughness, B = Metallic).

![Pack tab](images/pack.png)

1. **Fill the channel slots.** Drop an image onto the **Channel R / G / B / A** cards, or double-click a card to browse.
2. **Choose what each slot uses.** The dropdown under each slot picks the source channel of that image (**Use red / green / blue / alpha**). Pick **Constant white** or **Constant black** to fill a channel without an image.
3. Press **Pack now**. The result appears in the large preview. Use the **R/G/B/A** pill to check each channel landed where you expect.
4. Choose a **Format** (PNG, TGA, TIFF, BMP or JPEG) and press **Save packed map**.

> **Tips**
> - Use images of the same size; the output takes the size of the first filled slot (checked in R, G, B, A order).
> - A slot left empty becomes black, except **A**, which becomes white (fully opaque).
> - The **×** on a slot clears it.
> - The **Preset** list is a reminder of common layouts. It doesn't fill the slots yet.

---

## Unpack

Split a packed texture into its four channels, each saved as its own grayscale image.

![Unpack tab](images/unpack.png)

1. Drop a texture onto **Source texture**, or press **Load texture**. The four channel cards fill in straight away.
2. Each card has a **suffix** box (`_R`, `_G`, `_B`, `_A` by default). Change it to something meaningful, such as `_AO`, `_Roughness` or `_Metallic`.
3. Save in one of two ways:
   - the **↓** button on a card saves just that channel, or
   - **Save all channels** saves all four.

   Tick **Save next to the source (no dialog)** to write them straight into the source file's folder as `<name><suffix>.png`.

---

## Convert

Turn one kind of map into another. The preview shows the **Source** on the left and the **Result** on the right; drag the divider to compare. The preview updates as you move the sliders. It renders a 512 px copy for speed, and **Save result** renders the full-size file.

At the bottom of the tab:

- **Output resolution:** keep the source size, or resample to 512, 1024, 2048 or 4096 px (longest side).
- **PNG bit depth:** starts at the bit depth of the file you loaded (a 16-bit PNG gives 16-bit, anything else 8-bit). Click the other side to change it for this file.
- **Load map** and **Save result.** The save dialog suggests `<name>_height.png`, `_normal.png`, `_ao.png` or `_luminance.png`.

There are six modes: **Normal → Height**, **Height → Normal**, **Height → Ambient Occlusion**, **Base Color → Luminance**, **Base Color → Normal (DeepBump AI)** and **Normal → Ambient Occlusion**.

When you load a file, the mode is picked from its name: a normal map (a name containing `normal` or ending in your normal suffixes, such as `_n` or `_nrm`) starts in **Normal → Height**, a base color map (`basecolor`, `albedo`, `diffuse` or your albedo suffixes) starts in **Base Color → Luminance**, and anything else starts in **Height → Normal**. A mode that already fits the file is kept.

### Normal → Height

Rebuilds a height map from a normal map's slopes, keeping both the fine detail and the broad shapes.

![Normal to height](images/convert-normal-to-height.png)

| Setting | What it does |
|---|---|
| **Height intensity** | How far the surface rises and sinks from the baseline. |
| **Mid-point baseline** | The gray level of the flat surface (0.5 = middle gray). Raise it if the map is mostly dents, lower it if it's mostly bumps. |
| **Contrast** | Pushes heights toward the extremes (+) or flattens them (−), around the baseline. |
| **Surface blur** | Smooths small imperfections in the normal map before they become height noise (in output pixels). |
| **Flatten broad** | Turns down the large, gentle shapes. 0% keeps them; 100% gives a detail-only height map. |
| **Detail boost** | Turns up the fine detail. Broad shapes take most of the gray range, which can make detail look soft next to them; 1.5 to 2.5× brings back the crispness without losing the shapes. |
| **Normal map format** | **OpenGL (Y+)** for Blender, Maya, Substance and most tools. **DirectX (Y−)** for Unreal and 3ds Max. If the result looks inverted, like hills where there should be holes, switch this. |
| **Integration** | How the texture is joined up. See below. |

#### Integration: tileable, UV islands or mesh-aware

A normal map baked onto a model stores slopes **relative to each UV island's orientation**. If the converter treats the whole texture as one flat surface, islands affect each other through the gutters, and broad slopes on islands that are rotated in UV point in different directions on the model. The result is height that **steps at the seams**. Pick the integration that fits your texture:

| Integration | Use it for | What you add |
|---|---|---|
| **Tileable** | Tiling materials and anything without UV islands. The whole image is one continuous surface. | Nothing |
| **UV islands (mask)** | Baked maps when you want each island's broad shape kept. Each island is solved on its own and centred on the baseline, so heights at a seam can still differ. | A **UV mask**: islands filled white on black, or an **ID map** where each island has its own color |
| **Mesh-aware (3D)** | Baked maps where heights must **meet across seams**, for example displacement. The model tells the converter which island edges are the same edge on the mesh and how big each texel is on the surface, so the whole model is solved as one continuous surface. | The **low-poly model** as `.obj` with UVs |

![Mesh-aware settings](images/convert-integration-mesh.png)

**Using mesh-aware mode:**

1. Choose **Integration → Mesh-aware (3D)**. A **3D model** box appears below.
2. Drop the low-poly model onto it, or click it to browse. Use the same mesh and UV set the normal map was baked on, exported as **OBJ with UVs**. Triangles, quads and n-gons are all fine.
3. A message confirms how many UV islands and seams were found. The preview then updates, and **Save result** renders the full size.

The difference, rendered back onto the model (the blue line is the UV seam between two islands, the right one rotated 90° in UV):

![Seam comparison](images/seam-compare.png)

> **Notes**
> - Mesh-aware mode needs **non-overlapping UVs**. Mirrored or stacked islands share texels, so the app warns you if it finds overlaps.
> - Solving takes about 0.5 s for the preview, 1 to 2 s at 1K, 6 s at 2K and 20 to 30 s at 4K. Moving the tone sliders afterwards is instant.
> - Texels outside the islands (the gutter) are filled from the nearest island, so the result has padding for mipmaps.

### Height → Normal (Sobel)

Creates a tangent-space normal map from a grayscale height or displacement map.

![Height to normal](images/convert-height-to-normal.png)

| Setting | What it does |
|---|---|
| **Strength** | How steep the surface looks. The result is the same at any resolution. |
| **Smoothing** | Blurs the height first, which removes stair-stepping from 8-bit heights (in output pixels). |
| **Normal map format** | OpenGL or DirectX green channel, as above. |
| **Invert height** | Treat dark as high. Use it for depth maps or inverted displacement. |

### Height → Ambient Occlusion (HBAO)

Generates an AO map from a height map, using horizon-based ambient occlusion in Float32 so 16-bit heights stay smooth.

![Height to AO](images/convert-height-to-ao.png)

| Setting | What it does |
|---|---|
| **Radius** | How far each pixel looks for occluders (in output pixels). Bigger means broader, softer shadowing. |
| **Height depth** | How tall the height map is, compared to the texture's width. Increase it for deeper, darker crevices. |
| **Intensity** | Overall darkness of the occlusion. |
| **Contrast** | Gamma on the result. Above 1 deepens shadows, below 1 lightens them. |
| **Sampling** | **Detailed** (default) puts more samples close to each pixel, so fine cavities show up and large radii don't wash out. **Classic** spaces them evenly, as in earlier versions. |
| **Quality** | 8, 16 or 32 sample directions. Higher quality is smoother but slower to save. |

> **Tip:** use **16-bit** height maps where you can. 8-bit heights have only 256 levels, which shows up as contour lines in normals and AO. If an 8-bit height is all you have, a little **Smoothing** (Height → Normal) or a larger **Radius** (AO) hides the steps.

### Base Color → Luminance

Turns a color map into a grayscale luminance map, for example as a starting point for a height, roughness or mask map.

![Base Color to Luminance](images/convert-luminance.png)

| Setting | What it does |
|---|---|
| **Luminance equation** | **Rec. 709 / sRGB** (Y = 0.2126 R + 0.7152 G + 0.0722 B, the default), **Rec. 601** (0.299, 0.587, 0.114), **Rec. 2020** (0.2627, 0.6780, 0.0593), **Average** ((R + G + B) / 3) or **CIE L\*** (perceptual lightness). The formula in use is shown under the list. |
| **Linear light** | On (default): decodes sRGB first, weights the linear values (true luminance) and encodes the result back to sRGB. Off: weights the sRGB values directly (luma, as video does). CIE L\* always works in linear light. |
| **Stretch to full range** | Auto levels: the darkest pixel becomes black and the brightest white. |
| **Invert** | Swaps dark and light. |

### Base Color → Normal (DeepBump AI)

Predicts a normal map from a color image with [DeepBump](https://github.com/HugoTini/DeepBump), a neural network by Hugo Tini. It works best on photos and painted textures of surfaces such as stone, wood, fabric or ground.

![Base Color to Normal with DeepBump](images/convert-color-to-normal.png)

**First use:** press **Download model (27 MB)** in the settings on the left. The app asks before downloading, fetches `deepbump256.onnx` once from the DeepBump repository on GitHub, checks it, and keeps it in `%APPDATA%\GLMapPacker\DeepBump`. DeepBump runs in the **DeepBump plug-in**, a separate GPL-3.0 program in the `DeepBump` folder next to the exe (its source code is included there). It runs on the CPU through ONNX Runtime (`onnxruntime.dll`, in the same folder). If the folder is missing, the AI modes say so and every other mode keeps working.

| Setting | What it does |
|---|---|
| **Tile overlap** | The image is processed in 256 px tiles that overlap and blend. **Small** is fastest, **Large** blends the tiles most smoothly. |
| **Strength** | Scales the slopes of the predicted normals. 1 is DeepBump's own result, 0 is flat. |
| **Normal map format** | OpenGL (Y+) or DirectX (Y−). |

The preview runs the network on a 512 px copy, so fine detail can differ a little from the saved map, which runs at full resolution. Changing **Strength** or the format reuses the last result and is instant. On a 4-core processor a 2K map takes about 3 seconds with Medium overlap and 5 with Large.

### Normal → Ambient Occlusion

Generates an AO map straight from a normal map. The normal map is first integrated into a height field (the same solve as Normal → Height, tileable), then the [HBAO](#height--ambient-occlusion-hbao) settings apply: **Radius**, **Height depth**, **Intensity**, **Contrast**, **Sampling** and **Quality**. Set **Normal map format** to match your map.

![Normal to AO](images/convert-normal-to-ao.png)

---

## Atlas

Combine several materials into one texture atlas. Every material keeps the same spot in every map, so one set of UVs works for the albedo, normal, ORM and the rest.

![Atlas tab](images/atlas.png)

1. **Drop texture files** (or a whole folder) onto the **Layer Stack** or the preview, or press **Add textures**. Each material becomes one layer. Files are grouped into materials by name: `T_Rock_BaseColor.png`, `T_Rock_Normal.png` and `T_Rock_ORM.png` become one material **Rock** with three maps. The map type comes from the end of the file name:

   | Map | Recognised endings |
   |---|---|
   | Albedo | `_BaseColor`, `_Albedo`, `_Diffuse`, `_Color`, `_Col` |
   | Normal | `_Normal`, `_NormalGL`, `_NormalDX`, `_Nrm`, `_N` |
   | ORM | `_ORM`, `_ARM` |
   | Roughness, AO, Metallic | `_Roughness`, `_Rough`; `_AO`, `_Occlusion`; `_Metallic`, `_Metalness`, `_Metal` |
   | Emissive, Opacity, Height | `_Emissive`, `_Emission`; `_Opacity`, `_Alpha`; `_Height`, `_Displacement`, `_Bump` |

2. **Set each layer's size** with **◀ ▶** in its row (64 to 8192 px, the longest side; non-square textures keep their shape). New layers start at **Size for new materials**, but never larger than their source.
3. **Drag layers by their grip (⠿) to set the order.** The number in each layer's swatch is its place in the stack, and layer 1 is placed first: each layer takes the **top-most, then left-most** free spot, so the atlas fills from the top-left corner and moves down when a row is full. New layers join the bottom of the stack largest first, which packs tightly; drag to change it. (**Placement order → Largest first** ignores the stack and always packs as tightly as possible.)

   ![Reordering the layer stack](images/atlas-reorder.png)

4. Pick a map in the selector above the preview to check each atlas. Each tile is labelled with its layer number; click a layer to highlight its tile.
5. Choose **PNG** (8 or 16-bit) or **TGA** and press **Export atlas**. You pick the base name, for example `T_Atlas_BaseColor.png`, and every map is written next to it (`T_Atlas_BaseColor`, `T_Atlas_Normal`, `T_Atlas_ORM`, …), plus `T_Atlas_layout.json`.

| Setting | What it does |
|---|---|
| **Atlas size** | 512 to 8192 px square. |
| **Padding between tiles** | Gap between materials. Each tile's edge pixels are stretched into it, so mipmaps don't bleed neighbouring colours or grey. |
| **Occlusion / roughness / metallic** | **Packed ORM atlas** or **Separate R, AO, M atlases**. Materials can mix both forms: separate maps are packed into ORM (or an ORM is split) as needed. |
| **Shrink all to fit when full** | When the materials don't fit, halves every size (keeping their proportions) until they do. Turn it off to see which ones don't fit; they're marked red in the list. |

> **Notes**
> - A material without a map gets a neutral value in that atlas: mid grey albedo, flat normal, ORM (1, 0.5, 0), black emissive, white opacity.
> - The layout file lists each material's pixel rectangle and the `uvScale` / `uvOffset` that move its 0 to 1 UVs into the atlas (V up, as in Maya, Blender and most engines): `uv' = uv × uvScale + uvOffset`.
> - Mixing OpenGL and DirectX normal maps in one atlas isn't converted; flip the odd ones out first with **Utility → Flip Y**.

---

## Merge

Combine several of a model's materials into **one** material with one texture set, using the model's UVs to decide which material owns each texel. Useful when a model has one UV channel but several materials (so it needs several textures), and you want it to draw in a single pass.

Merge reads **OBJ** and **glTF / GLB**.

1. Drop your model on the **Model** box. GL Map Packer lists its materials and auto-fills each one's textures from the model's `.mtl` or glTF material (and from sibling files named after the material). It reports the vertex, triangle and material counts.
2. For any material, click its name and fill or change its **Albedo, Normal, Roughness, Metallic, AO** and **Height** slots. Drop a file on a slot, or clear it with the ×.
3. Tick the materials you want to combine. The **UV preview** tints each material's faces and the status line checks for overlap:
   - *No UV overlap* means the materials sit in different parts of the 0 to 1 UV space and merge cleanly.
   - *Overlap* (shown in red) means two selected materials share texels; the material higher in the list wins there. Overlap **inside one material** (for example mirrored or stacked UVs) is fine and is ignored.
4. Choose the **output resolution** (Auto uses the largest source), the **edge bleed** (a few pixels keep the island borders clean under filtering and mipmaps), and what to **export**: the merged **textures**, the **model** collapsed to one material, or both. Pick the PNG bit depth.
5. Press **Combine and export**. The merged maps and model are written to a `<model>_merged` folder next to the model (OBJ stays OBJ, glTF/GLB is written as GLB).

## Validator

Check a PBR texture set (metal/roughness) against physically based ranges, see exactly which texels break them, and fix them by hand or with one click.

![Validator](images/validator.png)

1. **Load the maps**: drop a whole texture set onto the preview or the **Texture set** card (maps are assigned by file name), or drop/click each slot: **Albedo**, **Normal**, **ORM**, or separate **Roughness**, **Metallic** and **AO**.
2. The **Results** list shows the share of texels failing each check, and the preview marks them in the check's colour, with moving stripes if **Animated warning stripes** is on. Drag the divider to compare **Original** with **Validated** (the fixed maps plus warnings). The selector above the preview switches between the maps.
3. Fix the problems:
   - press **Auto-correct** to set every fix needed for all enabled checks to pass (a message says what it changed), or
   - adjust them yourself in the **Albedo**, **ORM** and **Normal** tabs on the right. **Reset fixes** puts everything back.
4. Press **Save fixed maps**. Only maps that the fixes change are saved, as `<name>_fixed.png` (8 or 16-bit), and the result is checked again at full resolution.

![After Auto-correct](images/validator-autocorrect.png)

**Checks** (right-hand **Checks** tab):

| Check | Fails when | Default |
|---|---|---|
| **BaseColor range** | a non-metal texel's brightness is below **Min** or above **Max** (sRGB 0 to 255) | 30 to 240 |
| **Metal reflectance** | a metal texel (metallic ≥ 0.5) reflects less than **60%** or **70%** (sRGB brightness 153 or 179) | 70% |
| **Roughness range** | roughness is below **Min** or above **Max** | 0.05 to 1.00 |

**Fixes:**

| Tab | Controls |
|---|---|
| **Albedo** | **Fix too-dark**, **Fix too-bright** and **Fix metal reflectance** (0 to 100%). They pick out the illegal texels and ease them into the legal range, keeping hue and gradients (no flat clipping). |
| **ORM** | Pick **AO**, **Roughness** or **Metallic**, then **Min value**, **Max value**, **Mid-grey shift** and **Contrast** for that channel. Works on the ORM map or on the separate map. |
| **Normal** | **Intensity**: 0 is flat, 1 unchanged, above 1 stronger. |

> **Notes**
> - Brightness is the colour's luminance (computed in linear light) expressed in sRGB 0 to 255, as most PBR guides quote it.
> - Auto-correct makes the smallest change for each problem: it only turns on the albedo fixes that are needed, and remaps roughness only on the side that is out of range.

---

## Utility

Quick operations on a single texture. Operations stack: each **Apply** runs on the current result. Pick a **Tool** at the top: **Adjust** or **Edit size**.

![Utility tab](images/utility.png)

1. Drop a texture onto the preview, or press **Load texture**.
2. Pick a **Tool** and an **Operation**, and set its options.
3. Press **Apply**. Drag the divider to compare **Original** and **Result**.
4. Choose a **Format** and press **Save result**. It's saved as `<name>_util.<ext>`.

To start over, load the file again.

**Adjust**

- **Flip Y**: converts a normal map between OpenGL and DirectX.
- **Flip vertical** or **Flip horizontal**: mirrors the whole image.
- **Invert RGB**: makes a negative, for example roughness ↔ smoothness.

**Edit size**

![Utility: Edit size](images/utility-edit-size.png)

- **Tiling**: repeats the texture **Tiles across** × **Tiles down** times (1 to 8 each). **Keep original size** scales the tiled result back to the original size. **Offset by half** shifts the image by half its width and height, so the texture's edges meet in the middle: a quick way to check that it tiles without seams.
- **Resize**: pick a **Longest side** preset (256 to 8192 px) or type a **Width** and **Height**. **Keep aspect ratio** makes the other side follow. **Filter**: **Smooth** (soft, no ringing), **Sharp (Lanczos)** (crisp edges) or **Nearest** (pixel art, ID maps and masks, no new colors).
- **Upscale**: enlarges ×2 or ×4. **Method**: **AI (DeepBump)** adds detail while enlarging and works best on color maps, for images up to 2048 px (512 to 2048 px takes about 11 seconds on a 4-core processor); it needs the DeepBump plug-in and its upscale model (17 MB), downloaded once on first use like the normal map model in Convert. **Sharp (Lanczos)** and **Smooth** are plain filters that work offline on any image.
- **Fill alpha**: sets the alpha channel of every pixel to the **Alpha** value, from 0 (fully transparent) to 1 (fully opaque) in steps of 5%. Save as PNG, TGA or TIFF to keep the alpha.

The size tools go up to 8192 px.

---

## Renamer

Rename a whole folder of textures safely. Nothing is renamed until you confirm.

![Renamer tab](images/renamer.png)

1. Press **Browse** and choose a folder.
2. Fill in any of the rules. They apply in this order:
   1. **Search / Replace with:** replaces text in the name. It's case-sensitive, and the extension is never touched.
   2. **Prefix / Suffix:** added to the front or end of the name.
   3. **Increment index:** appends a number, for example `_01`. The value is how many digits to use, and 0 turns numbering off.
3. Options:
   - **Include subfolders** renames inside subfolders too.
   - **Keep file extension**, when unticked, lets the rules affect the extension as well.
4. Check the **Preview**: the current name is on the left and the new name on the right. A new name in red marks a problem, such as two files ending up with the same name. Those files are skipped.
5. Press **Rename files** and confirm.

The example above turns `T_rock_*.png` into `Cliff_*_01.png`, `Cliff_*_02.png` and so on.

---

## Batch

Run the tools over a whole folder at once: pack, unpack, flip, resize, convert, auto-correct and rename, chained in a stack. Nothing changes on disk until you press **Run batch**, and the **Preview** shows exactly what will be written.

![Batch tab](images/batch.png)

1. **Source folder:** press **Browse**, or drop the folder (or any file in it) on the card. Tick **Include subfolders** to go deeper; `RAW` folders and the output subfolder are skipped.
2. **Operation stack:** pick a step from **+ Add operation…**. Steps run top to bottom, each on the result of the steps above it, so they chain: pack the maps, then rename the packed file. Drag a row to reorder it, use its switch to turn it off without deleting it, and **×** to remove it. Click a step to edit it under **Step settings**.
3. **Preview** lists every file the batch will write, what it is made from and the steps that make it. Notes in yellow flag things like a pack set with a missing map; a result in red replaces a file that already exists.
4. **Export:** choose the **Format** (*Same as source* keeps each file's format), the **Bit depth**, where to **Save to** (the same folder, a subfolder, or another folder) and what happens to the **Source files after processing**:
   - **Keep**: they stay where they are.
   - **Move**: they move into a `RAW` folder next to them.
   - **Delete**: they go to the Recycle Bin.

   Only files that were replaced (packed, flipped, renamed…) are moved or deleted. A file a step only reads, such as the input of a conversion, stays where it is.
5. Press **Run batch**. While it runs, the button turns into **Cancel**.

**Steps:**

| Step | What it does | Settings |
|---|---|---|
| **Pack channels** | Groups files by the name before the suffix and packs each group into one texture: `T_Rock_AO` + `T_Rock_Roughness` + `T_Rock_Metallic` → `T_Rock_ORM`. | A suffix per channel (several separated by commas, such as `_AO, _Occlusion`), which channel of that file to **Read**, what to do **If missing** (fill black, fill white or skip the set), and the **Output suffix**. Leave A empty for an RGB texture. |
| **Unpack channels** | Splits matching files into greyscale maps: `T_Rock_ORM` → `T_Rock_AO`, `T_Rock_Roughness`, `T_Rock_Metallic`. | The suffix to unpack and an output suffix per channel (empty skips that channel). |
| **Flip green**, **Flip vertical**, **Flip horizontal**, **Invert RGB** | The Utility tab's operations, in place. | Which files, by suffix (empty means every file). |
| **Resize** | Scales matching files. | Longest side (with *Only shrink*) or a percentage. |
| **Normal → Height**, **Height → Normal**, **Height → AO** | The Convert tab's conversions. Each result is a new file next to its input. | Input and output suffix, and the conversion's main sliders. |
| **PBR auto-correct** | The Validator's Auto-correct on each albedo + ORM set. The fixed maps keep their names. | Albedo and ORM suffixes, metal reflectance 60 or 70%. |
| **Rename** | Search and replace, then prefix, then suffix, on every file name (or only on files changed above). | Leave *Prefix to replace* empty to add the new prefix to every name; the same for suffixes. |

![Rename step](images/batch-rename.png)

> **Notes**
> - Suffixes match the end of the file name, in any case. A `_` or `-` in front of them is ignored when grouping, and an output suffix without one gets an underscore.
> - Results are written to temporary files first. Sources are moved or deleted only after the results are saved, and the sources of a result that failed are left alone.
> - **Save stack…** and **Load stack…** keep a stack (with its export settings) as a `.glbatch` file. The current stack and folder are also remembered between sessions.
> - A renamed file that keeps its format is copied byte for byte, not re-encoded. With bit depth **Source**, Height and AO results are saved as 16-bit PNG.
> - Normal → Height in a batch uses the *Tileable* integration; for UV islands or a mesh, use the Convert tab.

---

## Injector

Collect a material's textures and send them to Maya or Blender as a ready-made material.

![Injector tab](images/injector.png)

**In GL Map Packer:**

1. Drop textures onto the rows: **Albedo**, **Roughness**, **Metallic**, **Normal**, **Ambient Occlusion**, **Opacity** and **Emission**. All rows are always shown; leave the ones you don't need empty. With **Software** set to Blender, an **ORM** row appears in its own section below them for an already packed ORM texture (see **Packed ORM** below). The **×** clears a row.

   Or drop several files at once, on the **Texture maps** card or on any row: each file goes to the slot its suffix names, using the suffixes in **Settings > Naming** (for example `_BaseColor`, `_Roughness`, `_N`, `_AO`). Files that match no slot, such as a `_Height` map (or an `_ORM` map when Software is Maya), and a second file for a slot already filled by the same drop are left out and listed in a message. Rows that no file matched keep what they had. A single file dropped on a row always goes into that row.
2. Pick the **Software**: **Maya** or **Blender**.
3. Pick a **Shader type**. For Maya: **OpenPBR** (`openPBRSurface`) or **USD** (`usdPreviewSurface`). For Blender it is always **Principled BSDF**.
4. The **Material name** is worked out from the file names. For example, `T_rock_albedo.png` gives `M_rock`.
5. Press **Export preset**. For Maya this writes `%TEMP%\maya_bridge\material_preset.json`; for Blender, `%TEMP%\blender_bridge\material_preset.json`.

**In Maya (2023 or newer):**

1. Copy [`Injector.py`](../Injector.py) into your Maya scripts folder, for example `Documents\maya\scripts`, or press **Install for Maya** in **Settings > Injector**.
2. In the Script Editor (Python tab), run the command below. **Settings > Injector** has a **Copy run command** button for it, already set up for your install folder, bridge folder and **Assign to selection** choice:

   ```python
   import Injector
   Injector.import_preset(assign_to_selection=True)
   ```

This creates the shader, its shading group and the file nodes, with color spaces set per map and the normal map wired through a tangent-space bump node. With `assign_to_selection=True`, the material is also assigned to the selected objects. If your Maya doesn't have the requested shader, the script falls back to `aiStandardSurface`, then `standardSurface`, then `lambert`.

**In Blender (2.83 to 4.x):**

1. Go to **Edit > Preferences > Add-ons > Install...**, pick [`Injector_Blender.py`](../Injector_Blender.py) and enable **GL Map Packer Injector**. Or press **Install for Blender** in **Settings > Injector**, which copies it into your add-ons folder, then enable it.
2. Select the objects to receive the material.
3. In the 3D Viewport, open the sidebar (**N**), go to the **GL Injector** tab and press **Import preset**. You can also search for **Import GL Map Packer preset** with **F3**.

   Without the panel: press **Copy run command** under Blender in **Settings > Injector** and paste the command into the Python Console (Scripting workspace).

This builds a Principled BSDF material with an Image Texture node per map: Albedo in sRGB, the other maps as Non-Color, the normal map through a Normal Map node, Opacity on Alpha (with hashed blending) and Emission on the emission color. When an AO map is set, it is multiplied into Base Color (untick **Multiply AO into Base Color** to leave it out). Leave the path field empty to read the `%TEMP%` preset, or pick a preset file. If no Blender preset exists, the add-on reads the Maya one. Importing again rebuilds the same material instead of making a copy.

**Import as ORM (Blender only):** tick it under **Shader type** before **Export preset**. The app packs AO into red, Roughness into green and Metallic into blue, and saves the result as `T_<name>_ORM.png` next to the roughness map (the prefix and `_ORM` suffix come from **Settings > Naming**). A missing map is filled like the Batch pack step: AO and Roughness white, Metallic black. The PNG is 16-bit when any input is. The preset then sends this one texture instead of the three maps, and the add-on splits it with a **Separate Color** node: green to Roughness, blue to Metallic, and red multiplied into Base Color as AO. If the file already exists, the app asks before replacing it (see **Settings > Files**). The checkbox is remembered between sessions.

**Packed ORM (Blender only):** if you already have an ORM texture (AO in red, Roughness in green, Metallic in blue), drop it on the **ORM** row, or drop it with the other maps and its `_ORM` or `_ARM` suffix sorts it there. While the ORM row holds a file, the preset sends that texture as is: the **AO**, **Roughness** and **Metallic** rows are greyed out and marked *ignored, ORM loaded*, and **Import as ORM** is turned off because there is nothing to pack. Their files stay in the rows, so clearing the ORM row brings them back.

---

## Settings

Click the **gear** at the top right. Pick a section on the left; every change applies at once and is saved to `%APPDATA%\GLMapPacker\settings.json`.

![Settings: Appearance](images/settings.png)

**Appearance**

- **Theme:** **Light**, **Dark** or **Follow Windows** (switches with the Windows app mode). Click a theme card to use it: **Original Light**, **Paper** (warm, terracotta accent) or **Mint** (cool, teal accent) for light; **Original Dark**, **Midnight** (navy, violet accent) or **Graphite** (neutral grey, amber accent) for dark. With Follow Windows, your chosen light and dark themes are used in turn.
- **Interface size:** Auto follows the Windows display scale, or pick 75% to 200%. Press **Restart now** to apply it.
- **Reduce motion:** turns off the sliding tab pill, the toast animation and the animated warning stripes in the Validator.

![The Paper theme](images/settings-paper.png)

**Textures**

- **Normal map convention:** OpenGL (Y+) or DirectX (Y−), the starting choice in Convert and in new Batch steps.
- **Default output format** and **PNG bit depth:** used by Pack, Utility and Atlas. Convert and Atlas then follow the bit depth of the file you load.
- **Convert output resolution:** source size, or 512 to 4096 px.

**Naming**

![Settings: Naming](images/settings-naming.png)

- **Texture prefix** and **Material prefix** (`T_` and `M_`): removed from file names to find the material name; the material prefix starts Injector material names.
- **Map suffixes:** one comma-separated list per map type. Batch, Atlas, Convert and the Injector use them to recognize maps, so if your studio names albedo maps `_Col` or `_A`, add it once here. The first suffix in each list names new files (for example the Batch **Pack channels** output `_ORM`). **Reset suffixes** restores the defaults.

**Files**

- **Sources folder name:** where Batch moves processed sources when set to **Move** (`RAW` by default).
- **Delete sources:** to the Recycle Bin, or permanently.
- **Ask before replacing existing files**, **Open the output folder after saving**, and **Remember the Batch folder and stack between sessions**.

**Injector**

![Settings: Injector](images/settings-injector.png)

- **Default software:** Maya or Blender, for the Injector tab.
- **Assign to selection:** True or False. Sets `assign_to_selection` in the copied run commands; True also assigns the new material to the selected objects.
- **Bridge folder:** where presets are written; empty uses `%TEMP%`. With another folder, the run commands pass the preset path.
- **Maya** and **Blender** each have two steps:
  1. **Install:** pick an **Install folder** (empty uses `Documents\maya\scripts` for Maya and the add-ons folder of your newest Blender), then press **Install for Maya** or **Install for Blender**.
  2. **Copy the run command:** press **Copy run command** and paste it in Maya's Script Editor (Python tab) or Blender's Python Console. The command includes the install folder when it isn't one the software already searches.

**About** shows the version and credits (developed and maintained by Giacomo Liberio; free to use for commercial and non-commercial products), opens the settings folder, has **Reset all settings**, and credits the optional DeepBump plug-in. The tutorial opens from the **?** button in the header.

---

## Tips and shortcuts

- **Sliders:** drag them, or use the mouse wheel for fine steps. When a value differs from its default it turns blue and a **↺ reset** icon appears next to it; click it (or double-click the slider) to go back to the default.
- **Wrong normal direction?** If bumps look like dents in your engine, flip the green channel: use **Utility → Flip Y**, or switch **Normal map format** on the Convert tab.
- **Tileable textures:** blur, Sobel and AO wrap around the edges, so seamless textures stay seamless.
