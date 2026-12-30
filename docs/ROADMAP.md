# Roadmap

What comes after 2.0, in order. Size is relative: S, M or L. Nothing here is built yet.

## 1. Studio setup

| Feature | Size | What it is |
|---|---|---|
| Studio config file | M | One JSON file holds naming, channel packing presets, formats, Validator ranges and folders. It can lock or hide options, and the UI follows it. |
| Batch from the command line | S | `batch --stack game.glbatch --dir textures`, using the stacks the Batch tab already saves. Also an MCP tool. |
| Custom injector | M | Export the preset for any tool: choose the key names, then run your own script or command after export. |
| Merged material name | S | Type a name instead of the fixed `Merged`. |

The config file is found next to the exe, or at a path given in Settings or with `--config`. A shared network folder works, with access handled by Windows. Order: built-in defaults, then the user's settings, then the studio file, which wins for locked options.

## 2. Transfer textures between meshes

See the [plan](#plan-transfer-textures) below. Size: L.

## 3. Later

| Feature | Size | Note |
|---|---|---|
| Batch stack list, several stacks per run | M | For example source size and game size from one source. Each stack needs its own output folder so they can't overwrite each other. |
| Merge materials whose UVs overlap | M | Give each material its own tile and move its UVs there. Today overlapping UVs can't be merged cleanly. |
| FBX import | L | Read FBX, write GLB. Needs a reader of our own, since the app has no dependencies. |
| Optimize GLB | L | Resize and compress textures inside a GLB first. Mesh decimation only if there is demand. |

---

## Plan: transfer textures

Load a textured **source** mesh and a **destination** mesh with different UVs or topology, press **Transfer**, and get the source's textures laid out for the destination.

**Good for:** a re-unwrapped model, a retopologised model, LODs, moving several materials into one new UV layout.

### How it works

1. Rasterize the destination's UVs, so each texel knows its 3D position and normal.
2. Find the closest point on the source surface, using a search tree (BVH) over its triangles.
3. Read the source UV and material at that point, and sample every map there.
4. Write the values, then pad the island edges.

All maps share one lookup, so extra maps cost little.

### What the app already has

| Needed | Status |
|---|---|
| Load OBJ and glTF/GLB with object placement and textures | Done, in Merge |
| Material texture slots, dropping several files at once | Done, in Merge |
| UV rasterizer | Done, but must also return position and normal |
| Edge padding, 16-bit PNG, GLB export | Done |
| Closest-point search tree | New |
| Normal map conversion between meshes | New |

### Interface

The tab bar is full at the minimum window size, so **Merge** becomes **Mesh**, with a **Merge / Transfer** switch.

- **Source:** model, and its texture slots. A GLB fills them by itself.
- **Destination:** model only. It needs UVs.
- **Options:** resolution (Auto), padding, 8 or 16-bit. Under Advanced: search distance, and alignment (As placed / Fit to source).
- **Transfer**, then a preview per map with a coverage figure and missed areas in red.
- **Export:** textures, plus an optional GLB of the destination with the textures applied.

```bat
GLMapPacker.exe transfer --source old.glb --dest new.glb --out textures [--resolution 2048] [--distance N] [--fit]
```

### The hard parts

- **Normal maps can't just be copied.** Their colours are relative to each mesh's UV direction. Each normal is turned into 3D space with the source's tangents, then back with the destination's.
- **Thin or close surfaces**, such as cloth, fingers or the inside of a wall, can pick up the wrong side. Matches whose surface faces away are rejected and the next closest is used.
- **Alignment.** Both meshes must sit in the same place, at the same scale and in the same pose. The app compares their bounds and warns before running.
- **Overlapping or mirrored destination UVs.** One texel can't hold two results: the first wins, with a warning.
- **Source textures without padding** can leave dark seams. Source islands are padded before sampling.

### Not included

- Baking detail from high-poly geometry. This moves existing textures only. The same search tree makes it a natural next step.
- Unwrapping a destination that has no UVs.
- Matching different poses or shapes.

### Build order

1. Core and command line: colour, roughness, metallic, AO and height.
2. Normal maps.
3. Mesh tab with preview, coverage and export.
4. Fit to source, search distance, MCP tool, tutorial page.

### Done when

- The same mesh with new UVs gives a model that renders the same as the original.
- A retopologised mesh matches a Blender bake of the same pair closely, normal maps included.
- Multi-material sources land in one texture set without bleeding between materials.
- Misaligned meshes, missing UVs and overlaps give a clear message, never a silent bad result.
