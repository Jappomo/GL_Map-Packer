# GL Map Packer 2.0.5

**Download:** `GLMapPacker-2.0.5-Setup.exe` (installer, no admin rights needed) or `GLMapPacker-2.0.5.zip` (portable).
Requires Windows 10 or 11 with .NET Framework 4.8. The installer updates 2.0 in place and keeps your settings.

## New

- **Transfer textures between meshes**: the Merge tab is now **Mesh**, with an **Operation** picker: Merge materials or Transfer textures. Load a textured model and one with different UVs or topology, press Transfer, check each map and export the textures and model. Normal maps are converted to the new UVs. Also `transfer` on the command line and in the MCP server.

## Changed

- glTF materials with a plain base color and no texture now carry that color into a transfer.
- The Injector scripts are the same as in 2.0.
