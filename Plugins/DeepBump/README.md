# GL Map Packer DeepBump plug-in

`GLMapPacker.DeepBump.exe` runs the AI tools of GL Map Packer (Convert > Base Color → Normal and Utility > Edit size > Upscale (AI)). It is a **separate program**, released under the **GNU General Public License v3.0** (see `LICENSE.txt`), because it is built on [DeepBump](https://github.com/HugoTini/DeepBump) by Hugo Tini (GPL-3.0). The complete source code of the plug-in is in `src/`.

GL Map Packer itself contains no DeepBump code. It looks for `DeepBump\GLMapPacker.DeepBump.exe` next to `GLMapPacker.exe`, starts it as a command-line process, and exchanges images with it through temporary files. Without the plug-in, the AI modes say it isn't installed and everything else works.

## Folder layout (release zip)

```
GLMapPacker.exe
DeepBump/
  GLMapPacker.DeepBump.exe     the plug-in
  onnxruntime.dll              Microsoft ONNX Runtime 1.20 x64 (MIT)
  LICENSE.txt                  GPL-3.0
  README.md                    this file
  src/                         full source code, GLMapPacker.DeepBump.csproj
  licenses/                    ONNX Runtime licence and third-party notices
```

The models (`deepbump256.onnx`, 27 MB, and `upscale256.onnx`, 17 MB) are not included. The plug-in downloads them once from the DeepBump repository on GitHub, when asked, and checks each against a fixed SHA-256. GL Map Packer keeps them in `%APPDATA%\GLMapPacker\DeepBump`.

## Command line

```
GLMapPacker.DeepBump.exe version
GLMapPacker.DeepBump.exe status   --models <dir>
GLMapPacker.DeepBump.exe download normals|upscale --models <dir>
GLMapPacker.DeepBump.exe normals  --models <dir> --in <a.glf> --out <b.glf> [--overlap small|medium|large]
GLMapPacker.DeepBump.exe upscale  --models <dir> --in <a.glf> --out <b.glf> [--factor 2|4]
```

- Progress is printed to standard output as `progress N` lines (0 to 100), and `ok` on success.
- Errors go to standard error. Exit code 0 is success, 1 is an error, 2 is a usage error.
- `normals` returns a 3-channel tangent-space normal map (OpenGL, Y+), values 0 to 1.
- `upscale` takes images up to 2048 px and returns RGB only (any alpha is ignored).

### .glf image files

Little-endian, uncompressed:

| Bytes | Content |
|---|---|
| 4 | ASCII `GLF1` |
| 4 | width (int32) |
| 4 | height (int32) |
| 4 | channels (int32, 1 to 4) |
| width × height × channels × 4 | float32 values, row by row from the top, channels interleaved, 0 to 1 |

## Building

With the .NET SDK (6 or newer):

```bat
dotnet build GLMapPacker.DeepBump.csproj -c Release
```

`Source/build.bat` builds it together with the app and puts it in `Source/bin/Release/DeepBump`. Copy `onnxruntime.dll` (x64, version 1.20 or newer) into the same folder.

## Licence

Copyright (C) 2026 Giacomo Liberio. This program is free software: you can redistribute it and/or modify it under the terms of the GNU General Public License as published by the Free Software Foundation, either version 3 of the License, or (at your option) any later version. It is distributed WITHOUT ANY WARRANTY; see `LICENSE.txt`.

DeepBump: Copyright (C) Hugo Tini, GPL-3.0. ONNX Runtime: Copyright (c) Microsoft Corporation, MIT.
