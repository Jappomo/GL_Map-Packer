# Roadmap

What comes next, in order. Size is relative: S, M or L.

## 1. Studio setup

| Feature | Size | What it is |
|---|---|---|
| Studio config file | M | One JSON file holds naming, channel packing presets, formats, Validator ranges and folders. It can lock or hide options, and the UI follows it. |
| Batch from the command line | S | `batch --stack game.glbatch --dir textures`, using the stacks the Batch tab already saves. Also an MCP tool. |
| Custom injector | M | Export the preset for any tool: choose the key names, then run your own script or command after export. |
| Merged material name | S | Type a name instead of the fixed `Merged`. |

The config file is found next to the exe, or at a path given in Settings or with `--config`. A shared network folder works, with access handled by Windows. Order: built-in defaults, then the user's settings, then the studio file, which wins for locked options.

## 2. Later

| Feature | Size | Note |
|---|---|---|
| Batch stack list, several stacks per run | M | For example source size and game size from one source. Each stack needs its own output folder so they can't overwrite each other. |
| Merge materials whose UVs overlap | M | Give each material its own tile and move its UVs there. Today overlapping UVs can't be merged cleanly. |
| FBX import | L | Read FBX, write GLB. Needs a reader of our own, since the app has no dependencies. |
| Optimize GLB | L | Resize and compress textures inside a GLB first. Mesh decimation only if there is demand. |
| Bake from high-poly geometry | L | Normal, height and AO from a detailed mesh, on the search Transfer already uses. |
| Unwrap a mesh without UVs | L | So Transfer can take any destination. |

## Done

**Transfer textures between meshes** is in the Mesh tab, the command line and the MCP server. Checked against Blender's bakes of the same models, and by copying to a different layout and back.
