"""
GL Map Packer - Maya material importer
======================================

Reads the JSON preset written by the GL Map Packer "Injector" tab and builds a
shading network in Maya.

Pairs with the exporter contract:
    %TEMP%/maya_bridge/material_preset.json
    {
      "message":      "...",
      "materialName": "M_red_rock",
      "shaderType":   "openPBRSurface" | "usdPreviewSurface",
      "maps": { "albedo": "...", "roughness": "...", "normal": "...", ... }
    }

With "Import as ORM" in the app, or an ORM texture loaded in its ORM slot,
"maps" holds "orm" (AO in red, Roughness in green, Metallic in blue) instead
of "ao", "roughness" and "metallic". One Raw file node then drives all three:

    channel     openPBRSurface      usdPreviewSurface
    R  AO       baseWeight          occlusion
    G  Rough    specularRoughness   roughness
    B  Metal    baseMetalness       metallic

Map types a studio adds in Settings > Naming come in as file nodes with the right
colour space, not connected to the shader.

Usage inside Maya (Script Editor, Python tab):
    import Injector as imp
    imp.import_preset()                 # reads the default temp path
    # or an explicit file:
    imp.import_preset(r"C:/path/to/material_preset.json")
    # assign to current selection as you import:
    imp.import_preset(assign_to_selection=True)

Python 3 (Maya 2022+). No external dependencies. USD needs the mayaUsdPlugin that
ships with Maya; it is loaded when required. If this Maya has no openPBRSurface
node, standardSurface is built instead and a warning says so.
"""

import os
import re
import json
import tempfile

import maya.cmds as cmds


# --------------------------------------------------------------------------- #
#  Paths / IO
# --------------------------------------------------------------------------- #

def default_preset_path():
    """The fixed path the exporter always writes to: %TEMP%/maya_bridge/material_preset.json"""
    return os.path.join(tempfile.gettempdir(), "maya_bridge", "material_preset.json")


def read_preset(path=None):
    """Load and lightly validate the preset dict. Raises on missing file / bad JSON."""
    path = path or default_preset_path()
    if not os.path.isfile(path):
        raise IOError("Preset file not found: {}".format(path))

    with open(path, "r", encoding="utf-8") as fh:
        data = json.load(fh)

    if not isinstance(data, dict):
        raise ValueError("Preset root is not a JSON object.")
    if "shaderType" not in data:
        raise ValueError("Preset is missing 'shaderType'.")
    data.setdefault("maps", {})
    data.setdefault("materialName", "M_material")
    return data


# --------------------------------------------------------------------------- #
#  Shader-type routing
# --------------------------------------------------------------------------- #

# Per Maya node type: the plug and kind for each map slot, and values to set when a
# slot is used. Adding a shader is a table edit, not new branching code.
_STANDARD_PLUGS = {
    "albedo":    ("baseColor", "color"),
    "roughness": ("specularRoughness", "scalar"),
    "metallic":  ("metalness", "scalar"),
    "normal":    ("normalCamera", "bump"),
    "opacity":   ("opacity", "color"),
    "emission":  ("emissionColor", "color"),
    "ao":        ("base", "scalar"),
}

SHADER_TABLE = {
    "openPBRSurface": {
        "plugs": {
            "albedo":    ("baseColor", "color"),
            "roughness": ("specularRoughness", "scalar"),
            "metallic":  ("baseMetalness", "scalar"),
            "normal":    ("normalCamera", "bump"),
            "opacity":   ("geometryOpacity", "scalar"),
            "emission":  ("emissionColor", "color"),
            "ao":        ("baseWeight", "scalar"),
        },
        # Emission is off by default. 1000 nits shows the map at its own brightness;
        # emissionWeight only exists in newer versions.
        "values": {"emission": {"emissionLuminance": 1000.0, "emissionWeight": 1.0}},
    },
    "usdPreviewSurface": {
        "plugs": {
            "albedo":    ("diffuseColor", "color"),
            "roughness": ("roughness", "scalar"),
            "metallic":  ("metallic", "scalar"),
            "normal":    ("normal", "usd_normal"),
            "opacity":   ("opacity", "scalar"),
            "emission":  ("emissiveColor", "color"),
            "ao":        ("occlusion", "scalar"),
        },
        "values": {},
    },
    "standardSurface": {
        "plugs": _STANDARD_PLUGS,
        "values": {"emission": {"emission": 1.0}},
    },
    "aiStandardSurface": {
        "plugs": _STANDARD_PLUGS,
        "values": {"emission": {"emission": 1.0}},
    },
}

# Node types provided by a plug-in that may not be loaded yet.
SHADER_PLUGINS = {"usdPreviewSurface": "mayaUsdPlugin"}

# Tried in order when the requested shader does not exist in this Maya.
FALLBACKS = ("standardSurface", "aiStandardSurface")

# Packed ORM texture: which channel feeds which slot.
ORM_CHANNELS = (("ao", "R"), ("roughness", "G"), ("metallic", "B"))

# Slots that carry colour (sRGB). Everything else, the ORM included, is data (Raw).
COLOR_SLOTS = {"albedo", "emission"}


def _resolve_node_type(shader_type):
    """The node type to build: the requested one, or the closest one this Maya has."""
    plugin = SHADER_PLUGINS.get(shader_type)
    if plugin and shader_type not in cmds.allNodeTypes():
        try:
            cmds.loadPlugin(plugin, quiet=True)
        except Exception as exc:
            cmds.warning("Could not load {}: {}".format(plugin, exc))

    available = set(cmds.allNodeTypes())
    if shader_type in SHADER_TABLE and shader_type in available:
        return shader_type
    for candidate in FALLBACKS:
        if candidate in available:
            cmds.warning("This Maya has no '{}' shader; built '{}' instead."
                         .format(shader_type, candidate))
            return candidate
    raise RuntimeError("No supported shader found (wanted '{}').".format(shader_type))


# --------------------------------------------------------------------------- #
#  Node creation helpers
# --------------------------------------------------------------------------- #

def _unique(name):
    base, i = name, 1
    while cmds.objExists(name):
        i += 1
        name = "{}{}".format(base, i)
    return name


def _make_file_node(tex_path, slot, material_name, space=None):
    """Create a file + place2dTexture pair, set colorspace by slot, return the file node."""
    file_node = cmds.shadingNode(
        "file", asTexture=True, isColorManaged=True,
        name=_unique("{}_{}_file".format(material_name, slot)))
    place = cmds.shadingNode(
        "place2dTexture", asUtility=True,
        name=_unique("{}_{}_place2d".format(material_name, slot)))

    # Standard place2d -> file connections.
    for attr in ("coverage", "translateFrame", "rotateFrame", "mirrorU", "mirrorV",
                 "stagger", "wrapU", "wrapV", "repeatUV", "offset", "rotateUV",
                 "noiseUV", "vertexUvOne", "vertexUvTwo", "vertexUvThree",
                 "vertexCameraOne"):
        try:
            cmds.connectAttr(place + "." + attr, file_node + "." + attr, force=True)
        except Exception:
            pass
    cmds.connectAttr(place + ".outUV", file_node + ".uvCoord", force=True)
    cmds.connectAttr(place + ".outUvFilterSize", file_node + ".uvFilterSize", force=True)

    # Set before the path, so colour space file rules cannot override the choice below.
    try:
        cmds.setAttr(file_node + ".ignoreColorSpaceFileRules", True)
    except Exception:
        pass
    cmds.setAttr(file_node + ".fileTextureName", tex_path, type="string")
    space = space or ("sRGB" if slot in COLOR_SLOTS else "Raw")
    try:
        cmds.setAttr(file_node + ".colorSpace", space, type="string")
    except Exception:
        cmds.warning("Set the colour space of '{}' to {} by hand.".format(file_node, space))

    if not os.path.isfile(tex_path):
        cmds.warning("Texture not found: {}".format(tex_path))
    return file_node


def _connect(file_node, shader, plug, kind, material_name, channel="R"):
    """Wire a file node into a shader plug."""
    target = shader + "." + plug
    if kind == "scalar":
        cmds.connectAttr(file_node + ".outColor" + channel, target, force=True)
    elif kind == "color":
        cmds.connectAttr(file_node + ".outColor", target, force=True)
    elif kind == "usd_normal":
        # usdPreviewSurface takes the tangent-space normal itself, so the 0..1 texture is
        # expanded to -1..1 on the file node (what Maya's USD exporter expects too).
        cmds.setAttr(file_node + ".colorGain", 2, 2, 2, type="double3")
        cmds.setAttr(file_node + ".colorOffset", -1, -1, -1, type="double3")
        cmds.connectAttr(file_node + ".outColor", target, force=True)
    elif kind == "bump":
        bump = cmds.shadingNode("bump2d", asUtility=True,
                                name=_unique("{}_normal_bump2d".format(material_name)))
        cmds.setAttr(bump + ".bumpInterp", 1)  # 1 = tangent space normals
        cmds.connectAttr(file_node + ".outAlpha", bump + ".bumpValue", force=True)
        cmds.connectAttr(bump + ".outNormal", target, force=True)


# --------------------------------------------------------------------------- #
#  Main
# --------------------------------------------------------------------------- #

def _normalize_material_name(name):
    """The name from the preset, made valid for a Maya node.

    Collapses leading M_/T_ runs ('M_T_red_rock') to one 'M_'. Any other prefix
    (Settings > Naming in the app) is kept.
    """
    name = re.sub(r"[^0-9A-Za-z_]", "_", name or "").strip("_")
    stem = re.sub(r"^(?:[mt]_)+", "", name, flags=re.IGNORECASE)
    if not stem:
        return "M_material"
    if stem != name or stem[0].isdigit():
        return "M_" + stem
    return name


def build_material(preset):
    """Create the shader + shading group + texture network from a preset dict.
    Returns (shader_node, shading_group)."""
    material_name = _normalize_material_name(preset.get("materialName"))
    maps = {slot.lower(): path.replace("\\", "/")
            for slot, path in preset.get("maps", {}).items() if path}

    # Custom map types (Settings > Naming) and their colour space.
    custom = {k.lower(): v for k, v in (preset.get("customMaps") or {}).items()}

    node_type = _resolve_node_type(preset["shaderType"])
    table = SHADER_TABLE[node_type]
    plugs = table["plugs"]

    shader = cmds.shadingNode(node_type, asShader=True, name=_unique(material_name))
    sg = cmds.sets(renderable=True, noSurfaceShader=True, empty=True,
                   name=_unique(material_name + "SG"))
    cmds.connectAttr(shader + ".outColor", sg + ".surfaceShader", force=True)

    made = []
    for slot, tex_path in maps.items():
        if slot == "orm":
            continue
        if slot in custom:
            # A map type of the studio's own: loaded and named, for the artist to connect.
            made.append(_make_file_node(tex_path, slot, material_name, custom[slot]))
            print("[GL Map Packer] '{}' loaded as '{}'; connect it where your shader needs it."
                  .format(slot, made[-1]))
            continue
        if slot not in plugs:
            cmds.warning("Slot '{}' not supported by shader '{}', skipped."
                         .format(slot, node_type))
            continue
        plug, kind = plugs[slot]
        fn = _make_file_node(tex_path, slot, material_name)
        made.append(fn)
        _connect(fn, shader, plug, kind, material_name)
        for attr, value in table["values"].get(slot, {}).items():
            if cmds.attributeQuery(attr, node=shader, exists=True):
                cmds.setAttr(shader + "." + attr, value)

    # Packed ORM: one file node, one channel per input. Separate maps, if also present, win.
    if "orm" in maps:
        fn = _make_file_node(maps["orm"], "orm", material_name)
        made.append(fn)
        for slot, channel in ORM_CHANNELS:
            if slot not in maps:
                plug, kind = plugs[slot]
                _connect(fn, shader, plug, kind, material_name, channel)

    print("[GL Map Packer] Built '{}' ({}) with {} texture node(s)."
          .format(shader, node_type, len(made)))
    return shader, sg


def import_preset(path=None, assign_to_selection=False):
    """Read the preset JSON and build the material. Optionally assign to selection.
    Returns (shader, shading_group)."""
    preset = read_preset(path)
    msg = preset.get("message")
    if msg:
        print("[GL Map Packer] {}".format(msg))

    shader, sg = build_material(preset)

    if assign_to_selection:
        sel = cmds.ls(selection=True, long=True) or []
        meshes = cmds.ls(sel, dag=True, type="mesh", long=True) or []
        targets = sel + meshes
        if targets:
            cmds.sets(targets, edit=True, forceElement=sg)
            print("[GL Map Packer] Assigned '{}' to {} object(s)."
                  .format(shader, len(set(targets))))
        else:
            cmds.warning("assign_to_selection=True but nothing suitable is selected.")

    return shader, sg


# Allow "run script" directly in the editor.
if __name__ == "__main__":
    import_preset()
