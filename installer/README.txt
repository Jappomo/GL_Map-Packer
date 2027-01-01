GL Map Packer 2.0.5
===================

Texture toolkit for game art: Pack, Unpack, Convert (normal / height / AO),
Atlas, Mesh (merge materials, transfer textures between models), Validator,
Batch (process a whole folder), Utility (flip and invert), Renamer and a material Injector for Maya and Blender.

Requirements
------------
Windows 10 or 11 with .NET Framework 4.8 (already installed on Windows 10
version 1903 and later, and on Windows 11). Nothing to install.

Run
---
Double-click GLMapPacker.exe. You can keep it anywhere.

Settings
--------
Click the gear at the top right for themes (six, or follow Windows),
interface size, default formats, your own map suffixes, Batch file
handling, and the Maya and Blender importers. In Settings > Injector,
press Install, then Copy to put a ready run command on the clipboard
(Assign to selection: True or False).

Base Color to Normal
--------------------
Convert > Base Color -> Normal estimates a normal map from the image detail,
fully offline. No model download, no extra files. It works best on surface
textures (brick, stone, wood, fabric).

Studio setup
------------
To share one setup with a team (naming, presets, locked options, your own
Injector targets), open Settings > Studio. The studio-example folder holds a
complete example and the guide (STUDIO.md).

Command line and AI agents
--------------------------
The same GLMapPacker.exe runs headless when you pass a command, so scripts and
AI agents can call the operations directly (convert, merge, validate, pack,
resize and more). Run "GLMapPacker.exe help" for the list. For Claude Code,
Claude Desktop or Cursor, the mcp folder has a small MCP server; in the app see
Settings > Automation > Copy MCP config.

Maya importer (Injector)
------------------------
1. In GL Map Packer, open the Injector tab, drop your texture maps and press
   "Export preset". This writes %TEMP%\maya_bridge\material_preset.json
   Shader type picks OpenPBR or USD. Tick "Import as ORM" to pack AO,
   Roughness and Metallic into one texture, or load an ORM you already have.
2. Copy Injector.py into your Maya scripts folder, for example
   Documents\maya\scripts, or press "Install for Maya" in Settings > Injector
3. In Maya's Script Editor (Python tab) run:

       import Injector
       Injector.import_preset(assign_to_selection=True)

   If you had an older Injector.py, replace it and restart Maya.

Blender add-on (Injector)
-------------------------
1. In the Injector tab, set Software to Blender, drop your maps and press
   "Export preset". This writes %TEMP%\blender_bridge\material_preset.json
   A packed ORM texture you already have goes in the ORM slot; it is then
   sent instead of the AO, Roughness and Metallic maps.
2. In Blender: Edit > Preferences > Add-ons > Install..., pick
   Injector_Blender.py and enable "GL Map Packer Injector"
3. Select your objects, open the 3D Viewport sidebar (N), go to the
   "GL Injector" tab and press "Import preset"

Full guide with screenshots:
https://github.com/Jappomo/GL_FileRenamer/blob/main/docs/TUTORIAL.md
