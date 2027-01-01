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
| **Pack** | Combine up to four grayscale maps into the R, G, B and A channels of one texture. Presets for Unreal ORM, Unity HDRP mask and glTF label each channel and sort dropped files by suffix. |
| **Unpack** | Split a packed texture back into four grayscale channel images. |
| **Convert** | Normal → Height (tileable, UV-island or mesh-aware with an OBJ, so heights meet across UV seams), Height → Normal (Sobel), Height → Ambient Occlusion (HBAO), Base Color → Luminance (Rec. 709/601/2020, average or CIE L\*), Base Color → Normal (estimated from the image detail, offline), and Normal → Ambient Occlusion, with a live preview and 16-bit PNG output. |
| **Atlas** | Drop texture sets (Albedo, Normal, ORM or separate R/AO/M, Emissive…) into a layer stack, give each a size and drag to order them; they pack from the top-left corner into one atlas per map type, with a UV layout file. |
| **Mesh > Merge** | Load an OBJ or glTF/GLB model, assign each material its textures, pick which materials to combine, and bake them into one texture set using the UVs as masks. Detects UV overlap, and can re-export the model collapsed to a single material. |
| **Mesh > Optimize** | Shrink the textures inside a GLB or glTF, with a before/after of each. Geometry, rigs and animations stay untouched. |
| **Mesh > Transfer** | Copy every texture from one model to another with different UVs or topology, normal maps included, and export the new textures and model. |
| **Validator** | Check a PBR set: albedo brightness, metal reflectance (60/70%) and roughness ranges, shown as (animated) warnings on the textures with an original/validated split. Fix by hand (albedo fixes, per-channel ORM remap, normal intensity) or with **Auto-correct**, then save the fixed maps. |
| **Utility** | Adjust: flip the green channel (OpenGL ↔ DirectX normals), flip vertically or horizontally, or invert RGB. Edit size: tiling (with a seam check), resize (smooth, Lanczos or nearest), upscale ×2/×4 (Lanczos or smooth) and fill alpha in 5% steps. |
| **Renamer** | Batch-rename a folder with search/replace, prefix, suffix and numbering, with a live preview before anything changes. |
| **Batch** | Process a whole folder with a stack of steps (pack by suffix such as `_AO`/`_Roughness`/`_Metallic`, unpack, flip, resize, convert, PBR auto-correct, rename), with a live preview, export settings, and the sources kept, moved to `RAW` or deleted. |
| **Injector** | Drop a material's texture maps (several at once are sorted into the slots by suffix), choose the software (Maya or Blender) and export a preset that `Injector.py` builds into an OpenPBR or USD Preview Surface material in Maya, or that the `Injector_Blender.py` add-on builds into a Principled BSDF material in Blender. Either can pack AO, Roughness and Metallic into one ORM texture, or use an ORM you already have. |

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

**Installer:** **[⬇ GLMapPacker-2.0.5-Setup.exe](releases/GLMapPacker-2.0.5-Setup.exe?raw=true)** installs for your user (no admin rights), with Start menu and optional desktop shortcuts and an uninstaller.

**Portable:** **[⬇ GLMapPacker-2.0.5.zip](releases/GLMapPacker-2.0.5.zip?raw=true)** (under 1 MB) contains:

- `GLMapPacker.exe`: the app
- `Injector.py`: the Maya importer for the Injector tab
- `Injector_Blender.py`: the Blender add-on for the Injector tab
- `README.txt`: quick start

For the portable version, unzip it anywhere and double-click `GLMapPacker.exe`. Everything runs offline (Base Color → Normal estimates relief from the image detail, no AI model or download). If Windows SmartScreen warns about an unknown publisher, choose **More info → Run anyway**: the files aren't code-signed.

New to the tool? The **[tutorial](docs/TUTORIAL.md)** walks through every tab with screenshots.

## Studio setup

One shared file gives a whole team the same naming, packing presets, Validator ranges, Batch stacks and Injector targets, with options locked or hidden for artists. Your own tools can be Injector targets, with a script that runs after each export. See [`docs/STUDIO.md`](docs/STUDIO.md).

## Command line and AI agents

The same `GLMapPacker.exe` runs headless when you pass a command, so scripts, build pipelines and AI agents can call the operations directly instead of pushing pixels through a model:

```bat
GLMapPacker.exe convert --mode color-to-normal --in albedo.png --out normal.png
GLMapPacker.exe merge --model dino.obj --out merged/ --padding infinite
GLMapPacker.exe help
```

Each command prints a small JSON result. See [`docs/CLI.md`](docs/CLI.md) for the full reference. For Claude Code, Claude Desktop or Cursor, [`tools/mcp`](tools/mcp) is a tiny MCP server that exposes these as tools; in the app, **Settings → Automation → Copy MCP config** fills in the paths.

## Building from source

The C# source is in [`Source/`](Source). It's a Windows Forms app targeting .NET Framework 4.8.

1. Install the [.NET SDK](https://dotnet.microsoft.com/download) (version 6 or newer).
2. Run `Source/build.bat`, or from a terminal:

   ```bat
   cd Source
   dotnet build GLMapPacker.csproj -c Release
   ```

3. The program is written to `Source/bin/Release/GLMapPacker.exe`.

The installer is built with [NSIS](https://nsis.sourceforge.io) from the repository root: `makensis installer/GLMapPacker.nsi`.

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
```

## Notes

- **Bit depth.** Convert keeps 16-bit precision end to end. Pack, Unpack and Utility work at 8 bits per channel, and a 16-bit input on those tabs is reduced to 8-bit.
- **Mesh-aware Normal → Height** reads OBJ files and needs non-overlapping UVs. It takes about 6 s at 2K and 20 to 30 s at 4K.
- **AO speed.** Height → AO runs on the CPU across all cores, in about 1 to 2 s at 1024 px. A 4K save takes roughly 10 to 20 s, depending on the processor.
- **Screenshots.** The images in this README were captured from a Linux preview build, so the fonts differ slightly from Windows (Segoe UI).
