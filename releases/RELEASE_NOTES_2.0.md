# GL Map Packer 2.0

**Download:** `GLMapPacker-2.0-Setup.exe` (installer, no admin rights needed) or `GLMapPacker-2.0.zip` (portable: app, Maya `Injector.py`, Blender `Injector_Blender.py`, quick start).
Requires Windows 10 or 11 with .NET Framework 4.8.

## New

- **New logo and icon**: a new Map Packer app icon (exe, window and taskbar), and the full Map Packer logo at the top of **Settings > About**, drawn in the theme's text color. The source SVGs are in `docs/brand`.
- **Convert** gains three modes: **Base Color → Luminance** (Rec. 709 / sRGB, Rec. 601, Rec. 2020, average or CIE L*, in linear light or on sRGB values, with auto levels and invert); **Base Color → Normal**, which estimates a normal map from the image detail (offline), with a relief-detail, strength and OpenGL/DirectX settings; and **Normal → Ambient Occlusion**, which integrates the normal map and runs the HBAO settings on it.
- **Utility > Edit size**: **Tiling** (1 to 8 across and down, keep original size, offset by half to check seams), **Resize** (longest-side presets or exact size, keep aspect ratio, Smooth, Lanczos or Nearest), **Upscale** ×2 or ×4 (Lanczos or Smooth) and **Fill alpha** (0 to 1 in 5% steps). The flips and invert move under **Adjust**.
- **Settings** (gear at the top right, replacing the theme switch): six themes (Original Light and Original Dark plus Paper, Mint, Midnight and Graphite) or Follow Windows; interface size (Auto or 75 to 200%); reduce motion; default normal map convention, output format, PNG bit depth and Convert resolution; texture and material prefixes and a map suffix dictionary used by Batch, Atlas, Convert and the Injector; the Batch sources folder name, Recycle Bin or permanent delete, overwrite confirmation, opening the output folder after saving and remembering the Batch session; the Injector's default software, bridge folder and an Assign to selection toggle, plus a two-step setup for Maya and Blender: install the importer to any folder, then copy a ready run command to the clipboard. A **?** button in the header opens the tutorial. Saved in `%APPDATA%\GLMapPacker\settings.json`.
- **Transfer textures between meshes**: the Merge tab is now **Mesh**, with **Merge** and **Transfer**. Load a textured model and one with different UVs or topology, press Transfer, check each map and export the textures and model. Normal maps are converted to the new UVs. Also `transfer` on the command line and in the MCP server.
- **ORM for Maya**: **Import as ORM** and the **ORM** slot now work for Maya too. `Injector.py` drives OpenPBR (base weight, specular roughness, base metalness) or USD Preview Surface (occlusion, roughness, metallic) from the one texture's R, G and B channels. USD normal maps are now wired the way Maya expects, AO reaches the USD shader, OpenPBR emission is switched on, and the USD plug-in loads when needed. Reinstall `Injector.py` (Settings > Injector) and restart Maya.
- **Merge fixes**: glTF/GLB models now merge with textures the right way up, objects keep their placement, AO is read from the red channel, and materials you leave unticked keep their own textures. Drop several textures at once to fill a material's slots by suffix.
- **Injector for Blender**: the Injector tab has a **Software** choice (Maya or Blender). For Blender it writes `%TEMP%/blender_bridge/material_preset.json`, and the new `Injector_Blender.py` add-on (Blender 2.83 to 4.x) builds it into a Principled BSDF material with the right color spaces, a Normal Map node, AO multiplied into Base Color, Opacity and Emission, and assigns it to the selection. **Import as ORM** packs AO, Roughness and Metallic into one `T_<name>_ORM.png` next to the textures, and the add-on splits it with a Separate Color node. An existing ORM texture can be loaded in its own **ORM** slot instead; it is then sent as is and the AO, Roughness and Metallic slots are ignored. All map slots are always visible. Dropping several files at once sorts them into the map slots by suffix (Settings > Naming); files that match no slot are left out.
- **Tab order**: Batch now sits after Renamer, and Injector is always the last tab, set apart by a small separator.
- **Batch tab**: point it at a folder and build a stack of steps that run in order: **Pack channels** by suffix (`_AO`, `_Roughness`, `_Metallic` → `_ORM`), **Unpack channels**, **Flip green / vertical / horizontal**, **Invert RGB**, **Resize**, **Normal → Height / Height → Normal / Height → AO**, **PBR auto-correct** and **Rename** (search and replace, prefix, suffix). A live preview shows every file it will write. Export as the source format or PNG / TGA / TIFF / JPEG at 8 or 16 bits, to the same folder, a subfolder or another folder, and keep the sources, move them to `RAW` or send them to the Recycle Bin. Stacks can be saved and loaded as `.glbatch` files.
- **Validator tab**: checks a PBR texture set (albedo 30–240 sRGB, metal reflectance 60/70–100%, roughness range) and marks failing texels with colour-coded, optionally animated warnings, with an Original / Validated split. Fixes: albedo darks / brights / metal reflectance (hue-preserving, smooth), per-channel AO / roughness / metallic remap (min, max, mid-grey, contrast), normal intensity, and an **Auto-correct** button. Saves `_fixed` maps and re-checks them at full resolution.
- **Atlas tab**: drop texture sets into the **Layer Stack**, give each layer a size and drag layers to set the order. Layer 1 is placed first; layers pack top-left first, moving down when a row is full, into one atlas per map type (Albedo, Normal, ORM or separate R/AO/M, Emissive, Opacity, Height) with a shared layout, padding that bleeds edge colours for mipmaps, shrink-to-fit, and a `_layout.json` with each material's UV scale and offset.
- **Convert tab** with three map conversions and a live before/after preview:
  - **Normal → Height**: whole-image FFT Poisson integration, with height intensity, mid-point baseline, contrast and surface blur; OpenGL or DirectX input.
  - **Height → Normal**: Sobel gradient, with strength, smoothing and invert; OpenGL or DirectX output.
  - **Height → Ambient Occlusion**: horizon-based AO (HBAO), with radius, depth, intensity, contrast and quality.
  - Normal → Height **integration modes**: *Tileable* for tiling textures; *UV islands* (with a UV mask or ID map), which solves each island on its own and keeps broad shapes; and *Mesh-aware*, which reads the low-poly OBJ and stitches UV seams so heights meet across islands, even rotated ones. Plus *Flatten broad* and *Detail boost* sliders to balance broad shapes against fine detail.
  - Float32 processing and **true 16-bit PNG** input and output. The 8-bit / 16-bit toggle follows the loaded file.
  - Output resolution: source size, or 512 to 4096 px.
- **New interface**: card layout, segmented tabs, custom dropdowns and text fields, one accent color in light and dark themes, toasts and a status bar.
- **Slider reset icon**: a changed slider shows a ↺ button that returns it to its default.
- **Better previews**: wheel zoom, pan, Fit, R/G/B/A channel view, size and zoom readout, a draggable before/after divider, and drag-and-drop drop zones.
- **High-DPI support**, a dark title bar on Windows 10 and 11, and a new app icon.

## Fixes

- **TGA files can now be opened.** They appeared in every open dialog, but Windows' image library can't read TGA, so loading failed. GL Map Packer now has its own TGA reader (uncompressed and RLE; greyscale, colour and palette; 15 to 32-bit).
- **Height → AO is closer to baked AO.** A new *Detailed* sampling mode (the default; *Classic* keeps the old look) samples more densely near each pixel. Against a reference AO bake it scores 0.84 vs 0.81 correlation, at the same speed. The default radius is now 32 px.
- Dropping an image directly onto a Pack slot's preview now loads it.
- **Pack and Unpack no longer crash with "Bitmap region is already locked".** The background job locked the same bitmap the preview was drawing; it now works on its own copy.

## Notes

- Pack, Unpack and Utility still work at 8 bits per channel.
- AO runs on the CPU, in about 1 to 2 s at 1024 px and roughly 10 to 20 s for a 4K save.
