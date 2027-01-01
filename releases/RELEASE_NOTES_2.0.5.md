# GL Map Packer 2.0.5

**Download:** `GLMapPacker-2.0.5-Setup.exe` (installer, no admin rights needed) or `GLMapPacker-2.0.5.zip` (portable).
Requires Windows 10 or 11 with .NET Framework 4.8. The installer updates 2.0 in place and keeps your settings.

## New

- **Transfer textures between meshes**: the Merge tab is now **Mesh**, with an **Operation** picker: Merge materials or Transfer textures. Load a textured model and one with different UVs or topology, press Transfer, check each map and export the textures and model. Normal maps are converted to the new UVs. Also `transfer` on the command line and in the MCP server.
- **Studio setup**: one shared file (`glmap-studio.json`) sets naming, packing presets, Validator ranges, Batch stacks and Injector targets for a team, and locks or hides options. Settings > Studio saves your setup as one. See `docs/STUDIO.md` and the `studio-example` folder.
- **Optimize textures** in the Mesh tab: shrink the textures inside a GLB or glTF, with the new size and a before/after for each one. Geometry, rigs and animations are untouched.
- **Custom maps**: name up to 8 map types of your own in Settings > Naming, with their suffixes, for masks or shader maps. Pack presets, Atlas, Merge, Transfer and the Injector sort and carry them, alpha included. Maya and Blender load them as texture nodes. Reinstall the importer scripts from Settings > Injector.
- **Your own Injector targets**: choose the names in the preset and run your own import script after each export.
- **Batch and Injector without the window**: `batch` runs a saved stack over a folder, `inject` writes a material preset, and both are in the MCP server.
- **Merged material name**: type one in Merge, or leave it empty to use the first material's name.

## Fixed

- The **Preset** list in Pack had no effect. It now labels each channel, inverts roughness where a preset needs smoothness, sorts several dropped files by suffix and names the result.
- Packing maps of different sizes now scales them to the largest instead of leaving part of the texture empty.

## Changed

- New logo and icon, with a simpler icon for small sizes. Source files are in `docs/brand`.
- Settings are saved as changes only. Settings from earlier versions carry over.

- glTF materials with a plain base color and no texture now carry that color into a transfer.
