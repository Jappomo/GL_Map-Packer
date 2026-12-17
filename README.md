<p align="center">
  <img src="docs/images/icon.png" width="72" alt="GL Map Packer icon">
</p>

<h1 align="center">GL Map Packer</h1>

<p align="center">
  A small Windows toolkit for game texture work: pack and unpack channels, convert normal, height and AO maps,
  flip normals, batch-rename files and send materials to Maya or Blender.
</p>

<p align="center">
  <img src="docs/images/convert-height-to-normal.png" alt="GL Map Packer, Convert tab" width="900">
</p>

## Features

| Tab | What it does |
|---|---|
| **Pack** | Combine up to four grayscale maps into the R, G, B and A channels of one texture (ORM, mask maps and so on). |
| **Unpack** | Split a packed texture back into four grayscale channel images. |
| **Convert** | Normal → Height (tileable, UV-island or mesh-aware with an OBJ, so heights meet across UV seams), Height → Normal (Sobel), Height → Ambient Occlusion (HBAO), Base Color → Luminance (Rec. 709/601/2020, average or CIE L\*), Base Color → Normal with the DeepBump AI, and Normal → Ambient Occlusion, with a live preview and 16-bit PNG output. |
| **Atlas** | Drop texture sets (Albedo, Normal, ORM or separate R/AO/M, Emissive…) into a layer stack, give each a size and drag to order them; they pack from the top-left corner into one atlas per map type, with a UV layout file. |
| **Merge** | Load an OBJ or glTF/GLB model, assign each material its textures, pick which materials to combine, and bake them into one texture set using the UVs as masks. Detects UV overlap, and can re-export the model collapsed to a single material. |
| **Validator** | Check a PBR set: albedo brightness, metal reflectance (60/70%) and roughness ranges, shown as (animated) warnings on the textures with an original/validated split. Fix by hand (albedo fixes, per-channel ORM remap, normal intensity) or with **Auto-correct**, then save the fixed maps. |
| **Utility** | Adjust: flip the green channel (OpenGL ↔ DirectX normals), flip vertically or horizontally, or invert RGB. Edit size: tiling (with a seam check), resize (smooth, Lanczos or nearest), upscale ×2/×4 (DeepBump AI or filters) and fill alpha in 5% steps. |
| **Renamer** | Batch-rename a folder with search/replace, prefix, suffix and numbering, with a live preview before anything changes. |
| **Batch** | Process a whole folder with a stack of steps (pack by suffix such as `_AO`/`_Roughness`/`_Metallic`, unpack, flip, resize, convert, PBR auto-correct, rename), with a live preview, export settings, and the sources kept, moved to `RAW` or deleted. |
| **Injector** | Drop a material's texture maps (several at once are sorted into the slots by suffix), choose the software (Maya or Blender) and export a preset that `Injector.py` builds into a shading network in Maya, or that the `Injector_Blender.py` add-on builds into a Principled BSDF material in Blender (optionally packing AO, Roughness and Metallic into one ORM texture, or sending an ORM texture you already have). |

Also:

- **Live, comparable previews.** Wheel to zoom, drag to pan, view single channels (R/G/B/A), and drag the divider for a before/after comparison.
- **Float32 processing and true 16-bit PNG** reading and writing on the Convert tab, so height maps stay free of banding.
- **Settings** (the gear at the top right): six themes (Original Light and Dark, Paper, Mint, Midnight, Graphite) or follow Windows, interface size, reduce motion, the default normal map convention and output format, your own map suffixes and prefixes, the Batch sources folder name, overwrite and delete behaviour, and the Maya and Blender importers: install to any folder, then copy a ready run command (with an Assign to selection toggle).
- **High-DPI aware**, with a title bar that matches the theme on Windows 10 and 11.
- **Drag and drop everywhere:** drop files onto any preview or slot.
- **One portable `.exe`** with no installer and no dependencies.

<p align="center">
  <img src="docs/images/light-theme.png" alt="Light theme" width="700">
</p>

## Getting started

**Requirements:** Windows 10 or 11 with .NET Framework 4.8. It's already installed on Windows 10 (version 1903 and later) and on Windows 11.

### Download

**[⬇ GLMapPacker-2.0.zip](releases/GLMapPacker-2.0.zip?raw=true)** (about 5 MB) contains:

- `GLMapPacker.exe`: the app
- `Injector.py`: the Maya importer for the Injector tab
- `Injector_Blender.py`: the Blender add-on for the Injector tab
- `DeepBump/`: the optional DeepBump plug-in for the AI tools (see below); keep the folder next to the exe
- `README.txt`: quick start

Unzip it anywhere and double-click `GLMapPacker.exe`. There's nothing to install. The AI tools (Base Color → Normal and AI Upscale) run through the **DeepBump plug-in**, a separate program in the `DeepBump` folder that uses [DeepBump](https://github.com/HugoTini/DeepBump) by Hugo Tini. The plug-in is released under GPL-3.0 and ships with its full source code and licence; GL Map Packer only starts it as a command-line process and exchanges images with it through temporary files (see [`Plugins/DeepBump`](Plugins/DeepBump)). Its models (27 MB and 17 MB) aren't bundled and are downloaded once, after you confirm, the first time you use them. Everything else works without the plug-in. If Windows SmartScreen warns about an unknown publisher, choose **More info → Run anyway**: the exe isn't code-signed.

New to the tool? The **[tutorial](docs/TUTORIAL.md)** walks through every tab with screenshots.

## Building from source

The C# source is in [`Source/`](Source). It's a Windows Forms app targeting .NET Framework 4.8.

1. Install the [.NET SDK](https://dotnet.microsoft.com/download) (version 6 or newer).
2. Run `Source/build.bat`, or from a terminal:

   ```bat
   cd Source
   dotnet build GLMapPacker.csproj -c Release
   ```

3. The program is written to `Source/bin/Release/GLMapPacker.exe`.
4. For the AI tools, `build.bat` also builds the DeepBump plug-in from [`Plugins/DeepBump`](Plugins/DeepBump) into `Source/bin/Release/DeepBump`. Put `onnxruntime.dll` (x64, from the release zip or [ONNX Runtime's releases](https://github.com/microsoft/onnxruntime/releases), version 1.20 or newer) in that folder.

### Project layout

```
GLMapPacker.exe          ready-to-run build
Injector.py              Maya importer for presets from the Injector tab
Injector_Blender.py      Blender add-on for presets from the Injector tab
Source/
  GLMapPacker.csproj     project (net48), app.manifest, app.ico, build.bat
  GLMapPacker/
    MainForm.cs          window, header and the Pack/Unpack/Renamer/Injector tabs
    MainForm.Convert.cs  the Convert tab
    MainForm.Utility.cs  the Utility tab (Adjust and Edit size)
    MainForm.Batch.cs    the Batch tab
    BatchCore.cs         batch steps, planning by file name, and the safe run (temp files, RAW, Recycle Bin)
    ConvertCore.cs       Normal→Height (FFT / island / mesh), Height→Normal (Sobel), Height→AO (HBAO),
                         Base Color→Luminance, Base Color→Normal, Normal→AO
    DeepBump.cs          client that runs the DeepBump plug-in as a separate process
    EditSize.cs          tiling, resize filters (Lanczos, nearest) and fill alpha
    HeightSolver.cs      coarse-to-fine least-squares height solve for islands and UV seams
    UvMesh.cs            OBJ reader, UV islands, seams and texel rasterising
    FloatImage.cs        Float32 image, resampling
    PngIO.cs             8/16-bit PNG reader and writer
    ImageCore.cs         8-bit pack/split/flip and TGA/TIFF/BMP/JPEG saving
    RenameEngine.cs      rename planning and safe two-step renaming
    MaterialPreset.cs    preset JSON for the Maya and Blender bridges
    MainForm.Settings.cs the settings page (gear in the header)
    Settings.cs          preferences, saved to %APPDATA%\GLMapPacker\settings.json
    Ui.cs, Theme.cs      DPI scaling, fonts, the six themes, title bar, notifications
    *.cs                 themed controls (buttons, sliders, previews, toasts...)
docs/
  TUTORIAL.md            step-by-step guide
  images/                screenshots
Plugins/
  DeepBump/              the DeepBump plug-in (GPL-3.0, separate program): GLMapPacker.DeepBump.exe
    src/                 CLI, tiled inference, model download, ONNX Runtime binding
```

## Notes

- **Bit depth.** Convert keeps 16-bit precision end to end. Pack, Unpack and Utility work at 8 bits per channel, and a 16-bit input on those tabs is reduced to 8-bit.
- **Mesh-aware Normal → Height** reads OBJ files and needs non-overlapping UVs. It takes about 6 s at 2K and 20 to 30 s at 4K.
- **AO speed.** Height → AO runs on the CPU across all cores, in about 1 to 2 s at 1024 px. A 4K save takes roughly 10 to 20 s, depending on the processor.
- **Screenshots.** The images in this README were captured from a Linux preview build, so the fonts differ slightly from Windows (Segoe UI).
