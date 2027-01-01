# Studio setup

One file, `glmap-studio.json`, gives a whole team the same setup: naming, packing presets, Validator ranges, Batch stacks and Injector targets. It can lock options so artists don't change them, and hide the ones they don't need. The app and the command line both follow it.

A complete example is in [`tools/studio-example`](../tools/studio-example), and in the `studio-example` folder of the download.

## Start

1. Set the app up the way you want it.
2. Open **Settings > Studio** and press **Save as studio file**.
3. Open the file in a text editor and add presets, stacks, locks and hidden tabs (below).
4. Check it: `GLMapPacker.exe studio --config glmap-studio.json` lists what it provides and any mistakes.
5. Share it, in one of these ways:
   - put it next to `GLMapPacker.exe`,
   - choose it in **Settings > Studio** (a shared network folder works),
   - start the app with `--config <path>`, for example in a shortcut.

If more than one applies, `--config` wins, then Settings, then the file next to the app. Changes apply when the app restarts. If a network folder can't be reached, the app uses the last good copy and says so.

## The file

```json
{
  "studio": "Example Studio",
  "settings": { "naming.texturePrefix": "T_", "textures.directX": true },
  "customMaps": [
    { "name": "Wetness", "suffix": "_Wet, _Wetness" }
  ],
  "packPresets": [
    { "name": "Game mask", "r": "AO", "g": "Roughness", "b": "Metallic", "a": "Height", "suffix": "_ARMH" }
  ],
  "validator": { "albedoMin": 40, "albedoMax": 235 },
  "stacks": ["stacks"],
  "injectors": [],
  "lock": ["naming.*", "textures.directX", "validator.*"],
  "hide": ["tab.Atlas", "settings.Naming"]
}
```

Every entry is optional. Write paths with `/`, or `\\` for each backslash. Relative paths start at the file's folder. Entries starting with `_` are ignored, so you can use them for notes.

### settings

Values for the app's settings. An artist can still change one unless it's locked, and a later change in the file reaches everyone who hasn't.

| Name | Values |
|---|---|
| `naming.texturePrefix`, `naming.materialPrefix` | text |
| `naming.suffix.Albedo`, `.Normal`, `.Roughness`, `.Metallic`, `.AO`, `.ORM`, `.Height`, `.Emission`, `.Opacity` | suffixes separated by commas; the first names new files |
| `textures.directX`, `textures.png16` | `true` or `false` |
| `textures.format` | `Png`, `Tga`, `Tiff`, `Bmp`, `Jpeg` |
| `textures.convertResolution` | `0` (source size), `512`, `1024`, `2048`, `4096` |
| `files.rawFolder` | text |
| `files.deletePermanently`, `files.confirmOverwrite`, `files.openFolderAfterSave`, `files.rememberBatch` | `true` or `false` |
| `injector.orm`, `injector.blenderDefault`, `injector.assignToSelection` | `true` or `false` |
| `injector.bridgeFolder` | folder for presets; empty is `%TEMP%` |

### customMaps

Your own map types, for masks or shader maps the app has no built-in type for. Up to 8.

```json
"customMaps": [
  { "name": "Wetness", "suffix": "_Wet, _Wetness" },
  { "name": "Team Color", "suffix": "_TeamCol", "color": true }
]
```

`suffix` works like the built-in lists; left out, it is `_` and the name. `color` marks an sRGB color map; without it, the map is treated as a mask or data.

They fill the slots User 0, User 1 and so on in **Settings > Naming > Custom maps**. The ones in the file are locked; artists can still use the free slots.

Once defined, they are sorted by suffix in the Injector, Atlas, Merge and Transfer, and their names work in `packPresets` channels and in an injector's `maps`. All four channels are kept. In Batch, use their suffixes in a step, or fill a Pack step from a preset.

Maya and Blender get them as texture nodes with the right color space, not connected to the shader. A GLB can't hold them, so Merge and Transfer save them as files.

### packPresets

They appear first in the Pack tab's **Preset** list and in Batch's Pack step. Each channel is `Albedo`, `Normal`, `Roughness`, `Metallic`, `AO`, `ORM`, `Height`, `Emission` or `Opacity`, or `Smoothness` (roughness inverted), `White`, `Black`, a custom map's name, or nothing. Any other word is shown as a label for a map you load by hand.

### validator

`albedoMin` (0 to 100), `albedoMax` (200 to 255), `metalMin` (60 or 70), `roughMin` (0 to 0.5), `roughMax` (0.5 to 1).

### stacks

Batch stacks saved with **Save stack**: files, or folders of them. They appear in the Batch tab, and `batch --stack "name"` runs one without the app's window.

### lock and hide

`lock` takes any setting above, `validator.albedoMin` and the other ranges, and:

- `pack.preset`: only the studio's packing presets can be used.
- `batch.stack`: artists choose a studio stack and a folder, and can't change the steps.

`hide` takes:

- `tab.Pack`, `tab.Unpack`, `tab.Convert`, `tab.Atlas`, `tab.Mesh`, `tab.Validator`, `tab.Utility`, `tab.Renamer`, `tab.Batch`, `tab.Injector`
- `mesh.merge`, `mesh.transfer`, `mesh.optimize`
- `injector.maya`, `injector.blender`
- `settings.Appearance`, `settings.Textures`, `settings.Naming`, `settings.Files`, `settings.Injector`, `settings.Studio`, `settings.Automation`, `settings.About`

`naming.*` covers everything that starts with `naming.`.

This guides people; it isn't security. Someone can still run the app without the file.

### injectors

Your own targets in the Injector's **Software** list, next to Maya and Blender.

```json
{
  "name": "My Engine",
  "default": true,
  "shaders": { "Standard": "std_pbr", "Foliage": "std_foliage" },
  "output": "{temp}/my_engine/{material}.json",
  "maps": { "albedo": "baseColorMap", "orm": "maskMap", "emission": null },
  "keys": { "materialName": "name", "shaderType": "shader", "maps": "textures" },
  "extra": { "version": 1 },
  "run": ["python", "{studio}/import_material.py", "{preset}"]
}
```

| Entry | What it does |
|---|---|
| `shaders` | The **Shader type** list: what artists see, and what is written |
| `output` | Where the preset goes |
| `maps` | The name of each map in the preset: `albedo`, `roughness`, `metallic`, `normal`, `ao`, `opacity`, `emission`, `orm`. `null` leaves one out |
| `keys` | The names of the other entries |
| `extra` | Fixed values to add |
| `run` | A program and its arguments to start after each export |

`{material}`, `{preset}`, `{studio}` (the studio file's folder) and `{temp}` (the bridge folder) are filled in.

`run` starts a program from a shared file, so the app shows the command and asks each artist once. It asks again if the command or a script it names changes. Exit code 0 means success, and the last line printed is shown to the artist.
