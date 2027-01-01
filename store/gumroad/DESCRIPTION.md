# Gumroad listing: GL Map Packer

Images in this folder, in upload order:

| File | Use on Gumroad |
|---|---|
| `00_thumbnail.png` | Thumbnail (square, 1200 × 1200) |
| `01_hero.jpg` | First cover image (2560 × 1440, 16:9) |
| `02_overview.jpg` to `12_utility.jpg` | More cover images, in this order |

Price: set it to **$0+** so it is free, and people can still choose to tip.

---

## Name

GL Map Packer 2.0.5: free PBR texture toolbox

## Summary (one line)

Pack, convert, validate and batch-process PBR texture maps, then send the material straight to Maya or Blender. Free for Windows.

## Description

**GL Map Packer** is a free Windows toolbox for game and 3D artists who work with PBR textures. 10 tools, one software to rule them all. No install needed.

**Pack & Unpack**
Combine AO, Roughness, Metallic or any grayscale map into the R, G, B and A channels of one texture, with presets for Unreal ORM, Unity HDRP mask and glTF. Split any texture back into its channels.

**Convert**
- Base Color → Normal (estimated from the image detail, offline)
- Normal → Height, Height → Normal, Height → Ambient Occlusion
- Base Color → Luminance, Normal → Ambient Occlusion
- Float32 processing with 16-bit PNG output

**Validator**
Load a texture set and see every texel that breaks PBR rules (albedo range, metal reflectance, roughness range), with warning stripes on the texture. One click to auto-correct and save the fixed maps.

**Batch**
Build a stack of steps (pack, unpack, flip green, resize, convert, PBR fix, rename) and run it on a whole folder, with a live preview of every file it will write. Save stacks and reuse them.

**Atlas**
Pack several materials into one atlas per map type (Albedo, Normal, packed ORM) with padding and a UV layout file.

**Merge**
Load an OBJ or glTF/GLB model with several materials on one UV channel, and bake them into a single texture set by reading the UVs: each material's faces mask what it owns, so two materials become one. Assign each material's maps by dragging them into its slots, check for UV overlap in the preview, and export the merged textures plus the model collapsed to one material, so it draws in a single pass.

**Transfer**
Move every texture from one model to another with different UVs or topology: a new unwrap, a retopologised mesh, a LOD. Load both, press Transfer, check each map and export the textures and the model. Normal maps are converted to the new UVs, not just copied.

**Optimize**
Make a GLB smaller by shrinking the textures inside it. See the new size of each one, compare before and after, and export. Geometry, rigs and animations stay untouched.

**Utility & Renamer**
Tiling, resize, upscale ×2 or ×4 (Lanczos or smooth), fill alpha, flips and invert. Rename whole folders with search and replace, prefixes, suffixes and numbering.

**Injector for Maya and Blender**
Drop a material's maps and they sort themselves into the right slots by suffix. Export, then build the material in one click: OpenPBR or USD Preview Surface in Maya, Principled BSDF in Blender. In both you can pack AO, Roughness and Metallic into an ORM on export, or use an ORM you already have.

**Your pipeline, your rules**
Set your texture and material prefixes and the suffix list for every map type once: Batch, Atlas, Convert and the Injector all follow them. Tune the Validator's ranges (albedo sRGB, metal reflectance, roughness) and save Batch stacks as reusable presets.

**Studio setup**
Name your own map types and suffixes for masks and shader maps, and every tool sorts them. Share one file with your team: naming, packing presets, Validator ranges, Batch stacks and your own Injector targets, with options locked or hidden for artists. Run the same Batch stacks from the command line in your pipeline.

**Also**
Six themes, interface sizes from 75% to 200%, and a full illustrated tutorial.

## What's included

- An installer (no admin rights needed) and a portable version (unzip and run)
- `Injector.py` (Maya) and `Injector_Blender.py` (Blender add-on)
- Quick start guide

## Requirements

Windows 10 or 11 with .NET Framework 4.8 (included with current Windows 10 and 11). Everything runs offline; nothing to download.

