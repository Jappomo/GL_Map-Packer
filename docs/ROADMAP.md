# Roadmap

What comes next, in order. Size is relative: S, M or L.

## Next

| Feature | Size | Note |
|---|---|---|
| Batch stack list, several stacks per run | M | For example source size and game size from one source. Each stack needs its own output folder so they can't overwrite each other. |
| Merge materials whose UVs overlap | M | Give each material its own tile and move its UVs there. Today overlapping UVs can't be merged cleanly. |
| FBX import | L | Read FBX, write GLB. Needs a reader of our own, since the app has no dependencies. |
| Bake from high-poly geometry | L | Normal, height and AO from a detailed mesh, on the search Transfer already uses. |
| Unwrap a mesh without UVs | L | So Transfer can take any destination. |

## Done

**Optimize textures** inside a GLB is in the Mesh tab, the command line and the MCP server. Mesh decimation was left out: textures are most of the file, and engines and Blender already reduce meshes.

**Studio setup**: a shared studio file with locks and hidden options, Batch and the Injector from the command line, custom Injector targets, and a name for the merged material. See [STUDIO.md](STUDIO.md).

**Transfer textures between meshes** is in the Mesh tab, the command line and the MCP server. Checked against Blender's bakes of the same models, and by copying to a different layout and back.
