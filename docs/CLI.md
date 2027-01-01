# GL Map Packer command line

The same `GLMapPacker.exe` runs the GUI when you double-click it and runs **headless** when you pass a command, so scripts, build pipelines and AI agents can call the operations directly. Every command prints a small JSON result to stdout and returns exit code `0` (ok), `1` (error) or `2` (usage).

```bat
GLMapPacker.exe <command> [options]
GLMapPacker.exe help
```

## Commands

| Command | What it does |
|---|---|
| `version` | Print name and version. |
| `convert` | Normal/height/AO/luminance conversions. |
| `merge` | Combine a model's materials into one texture set by UV. |
| `transfer` | Copy textures from one mesh to another with different UVs or topology. |
| `batch` | Run a saved Batch stack over a folder. |
| `inject` | Write a material preset for Maya, Blender or a studio's own target. |
| `studio` | Check the studio file and list what it provides. |
| `validate` | Check a PBR set; optionally write auto-corrected maps. |
| `optimize` | Shrink the textures inside a GLB or glTF. |
| `pack` / `unpack` | Pack channels into one texture / split them out. |
| `resize` / `upscale` / `tile` / `fill-alpha` | Size and alpha edits. |
| `adjust` | Flip green (OpenGL/DirectX), flip, invert. |
| `atlas` | Pack a folder of texture sets into one atlas per map type. |

### convert
```bat
GLMapPacker.exe convert --mode <m> --in <file> --out <file> [--resolution N] [--strength S] [--detail fine|balanced|broad] [--format opengl|directx] [--invert] [--bits 8|16]
```
Modes: `normal-to-height`, `height-to-normal`, `height-to-ao`, `color-to-luminance`, `color-to-normal`, `normal-to-ao`.

### transfer
```bat
GLMapPacker.exe transfer --source <file> --dest <file> --out <dir> [--albedo f] [--normal f] [--roughness f] [--metallic f] [--ao f] [--height f] [--custom "Name=f;Name=f"] [--material name] [--resolution auto|N] [--distance percent] [--fit] [--format opengl|directx] [--samples 1|2] [--padding infinite|normal] [--bleed N] [--no-textures] [--no-model] [--bits 8|16]
```
Both models must be in the same place, size and pose (`--fit` handles different units or positions), and the destination needs UVs. A GLB source brings its own textures; the map options add or replace them, for every source material or only `--material`. `coverage_pct` in the result is how much of the destination found a source surface, and `warnings` says what to check.

### optimize
```bat
GLMapPacker.exe optimize --in <file.glb | file.gltf> [--out <file.glb>] [--max-size 2048] [--format jpeg|keep] [--quality 85] [--data-quality 88]
```
Writes `<name>_Optimized.glb` unless `--out` says otherwise, and never replaces the source. `--max-size 0` keeps the size. `--data-quality` is for normal maps and masks. Textures with transparency stay PNG, and only the textures change.

### batch
```bat
GLMapPacker.exe batch --stack <file.glbatch | studio stack name> --dir <folder> [--out <dir>] [--recurse] [--dry-run] [--allow-source-changes]
```
Runs a stack saved with **Save stack** in the Batch tab, with the same result as the tab. `--dry-run` lists every file it would write. A stack that moves or deletes its sources leaves them alone unless you pass `--allow-source-changes`. Existing outputs are replaced; `replaces` in the result says which.

### inject
```bat
GLMapPacker.exe inject --target <Maya | Blender | studio target> [--albedo f] [--roughness f] [--metallic f] [--normal f] [--ao f] [--opacity f] [--emission f] [--orm f] [--custom "Name=f"] [--shader name] [--material name] [--pack-orm] [--run]
```
`--custom` gives files for your own map types (see [STUDIO.md](STUDIO.md)). `--run` starts the target's import command after the export (studio targets only).

### studio
```bat
GLMapPacker.exe studio [--config <file>]
```
Exit code 0 means the studio file has no mistakes. See [STUDIO.md](STUDIO.md).

Every command takes `--config <studio file>`. It fails if that file can't be read, rather than running with other rules.

### merge
```bat
GLMapPacker.exe merge --model <file> --out <dir> [--resolution auto|N] [--padding normal|infinite] [--bleed N] [--materials a,b] [--name M_Name] [--no-textures] [--no-model] [--bits 8|16]
```

### validate
```bat
GLMapPacker.exe validate [--albedo f] [--normal f] [--roughness f] [--metallic f] [--ao f] [--fix --out-dir d] [--bits 8|16]
```

### pack / unpack
```bat
GLMapPacker.exe pack --r ao.png --g rough.png --b metal.png [--a mask.png] --out orm.png
GLMapPacker.exe unpack --in orm.png [--out-dir d]
```
A channel source may name a channel: `--r ao.png:R` (R, G, B, A, white, black).

### size and adjust
```bat
GLMapPacker.exe resize --in f --out f --width N --height N [--filter smooth|sharp|nearest]
GLMapPacker.exe upscale --in f --out f --factor 2|4 [--filter sharp|smooth]
GLMapPacker.exe tile --in f --out f --across N --down N [--keep-size] [--offset-half]
GLMapPacker.exe fill-alpha --in f --out f --alpha 0..1
GLMapPacker.exe adjust --in f --out f --op flip-green|flip-v|flip-h|invert
```

### atlas
```bat
GLMapPacker.exe atlas --dir <folder> --out <dir> [--size N] [--material-size N] [--padding N] [--name Atlas] [--bits 8|16]
```

## Example JSON result
```json
{"command":"merge","materials":2,"resolution":2048,"overlap_texels":0,"outputs":["...\\dino_Merged_BaseColor.png", "...\\dino_Merged.obj"],"ok":true}
```

The CLI reuses your saved Settings (map suffixes, defaults), so a command and the GUI produce identical files.

## AI agents (MCP)

For Claude Code, Claude Desktop or Cursor, see [`tools/mcp`](../tools/mcp) to expose these commands as MCP tools. In the app, **Settings → Automation → Copy MCP config** gives you a ready config.
