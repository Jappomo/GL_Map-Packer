"""
GL Map Packer - Blender material injector
=========================================

Reads the JSON preset written by the GL Map Packer "Injector" tab (Software:
Blender) and builds a Principled BSDF material.

Preset contract:
    %TEMP%/blender_bridge/material_preset.json
    {
      "message":      "...",
      "software":     "blender",
      "materialName": "M_red_rock",
      "shaderType":   "principledBSDF",
      "maps": { "albedo": "...", "roughness": "...", "normal": "...", ... }
    }

With "Import as ORM" in the app, or an ORM texture loaded in its ORM slot,
"maps" holds "orm" (AO in red, Roughness in green, Metallic in blue) instead
of "ao", "roughness" and "metallic". It is split with a Separate Color node.

If no Blender preset exists, the add-on also reads the Maya preset
(%TEMP%/maya_bridge/material_preset.json): the maps are the same.

Install:
    Edit > Preferences > Add-ons > Install... > pick Injector_Blender.py > enable
    "GL Map Packer Injector".

Use:
    3D Viewport > N panel > "GL Injector" tab > Import preset
    or F3 search "Import GL Map Packer preset".

From the Python console or a script:
    import Injector_Blender as inj
    inj.import_preset()                                # default temp path
    inj.import_preset(r"C:/path/to/material_preset.json")

Blender 2.83 to 4.x. No external dependencies.
"""

bl_info = {
    "name": "GL Map Packer Injector",
    "author": "GL Map Packer",
    "version": (1, 1, 0),
    "blender": (2, 83, 0),
    "location": "View3D > Sidebar > GL Injector",
    "description": "Import a GL Map Packer material preset as a Principled BSDF material",
    "category": "Material",
}

import json
import os
import tempfile

import bpy
from bpy.props import BoolProperty, StringProperty


# --------------------------------------------------------------------------- #
#  Paths / IO
# --------------------------------------------------------------------------- #

def default_preset_path():
    """Blender preset path, or the Maya one when only that exists."""
    temp = tempfile.gettempdir()
    blender = os.path.join(temp, "blender_bridge", "material_preset.json")
    maya = os.path.join(temp, "maya_bridge", "material_preset.json")
    if not os.path.isfile(blender) and os.path.isfile(maya):
        return maya
    return blender


def read_preset(path=None):
    """Load and lightly validate the preset dict. Raises on missing file or bad JSON."""
    path = bpy.path.abspath(path) if path else default_preset_path()
    if not os.path.isfile(path):
        raise IOError("Preset file not found: {}".format(path))
    with open(path, "r", encoding="utf-8") as fh:
        data = json.load(fh)
    if not isinstance(data, dict):
        raise ValueError("Preset root is not a JSON object.")
    if not isinstance(data.get("maps"), dict):
        data["maps"] = {}
    data.setdefault("materialName", "M_material")
    return data


# --------------------------------------------------------------------------- #
#  Node helpers
# --------------------------------------------------------------------------- #

# Principled BSDF socket names changed in Blender 4.0, so every slot lists the
# names to try in order.
SOCKETS = {
    "albedo":    ("Base Color",),
    "roughness": ("Roughness",),
    "metallic":  ("Metallic",),
    "normal":    ("Normal",),
    "opacity":   ("Alpha",),
    "emission":  ("Emission Color", "Emission"),
}

# Non-color data maps must not be colour-managed.
NON_COLOR = {"roughness", "metallic", "normal", "opacity", "ao", "orm"}

# Node labels for the image nodes.
LABELS = {"ao": "AO", "orm": "ORM"}


def _socket(node, names):
    for name in names:
        sock = node.inputs.get(name)
        if sock is not None:
            return sock
    return None


def _load_image(path):
    path = os.path.normpath(path)
    if not os.path.isfile(path):
        return None
    return bpy.data.images.load(path, check_existing=True)


def _image_node(nodes, image, key, location, space=None):
    node = nodes.new("ShaderNodeTexImage")
    node.image = image
    node.label = LABELS.get(key, key.capitalize())
    node.name = "GL_" + key
    node.location = location
    try:
        image.colorspace_settings.name = "Non-Color" if key in NON_COLOR or space == "Raw" else "sRGB"
    except TypeError:
        pass  # colour space not present in this OCIO config
    return node


def _find_principled(nodes):
    for node in nodes:
        if node.type == "BSDF_PRINCIPLED":
            return node
    return None


# --------------------------------------------------------------------------- #
#  Build
# --------------------------------------------------------------------------- #

def build_material(preset, multiply_ao=True):
    """Create (or rebuild) the material described by the preset. Returns (material, missing)."""
    name = preset.get("materialName") or "M_material"
    maps = preset.get("maps", {})

    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    links = mat.node_tree.links
    nodes.clear()

    out = nodes.new("ShaderNodeOutputMaterial")
    out.location = (400, 0)
    bsdf = nodes.new("ShaderNodeBsdfPrincipled")
    bsdf.location = (0, 0)
    links.new(bsdf.outputs["BSDF"], out.inputs["Surface"])

    missing = []
    images = {}
    for key, path in maps.items():
        if not path:
            continue
        img = _load_image(path)
        if img is None:
            missing.append(path)
        else:
            images[key] = img

    order = ["albedo", "orm", "ao", "roughness", "metallic", "normal", "opacity", "emission"]
    # Map types a studio adds in the app come in as image nodes, not connected.
    custom = preset.get("customMaps") or {}
    order += [key for key in custom if key not in order]
    y = 360
    tex = {}
    for key in order:
        if key in images:
            tex[key] = _image_node(nodes, images[key], key, (-700, y), custom.get(key))
            y -= 300

    # Packed ORM: split the channels. Separate maps, if also present, win.
    ao_out = tex["ao"].outputs["Color"] if "ao" in tex else None
    if "orm" in tex:
        r, g, b = _separate_rgb(nodes, links, tex["orm"].outputs["Color"], (-400, tex["orm"].location.y))
        if ao_out is None:
            ao_out = r
        if "roughness" not in tex:
            links.new(g, _socket(bsdf, SOCKETS["roughness"]))
        if "metallic" not in tex:
            links.new(b, _socket(bsdf, SOCKETS["metallic"]))

    # Base colour, with AO multiplied in when both exist.
    if "albedo" in tex:
        color_out = tex["albedo"].outputs["Color"]
        if ao_out is not None and multiply_ao:
            mix = _multiply_node(nodes, links, color_out, ao_out)
            color_out = mix
        links.new(color_out, bsdf.inputs["Base Color"])

    for key in ("roughness", "metallic"):
        if key in tex:
            links.new(tex[key].outputs["Color"], _socket(bsdf, SOCKETS[key]))

    if "normal" in tex:
        nmap = nodes.new("ShaderNodeNormalMap")
        nmap.location = (-250, tex["normal"].location.y)
        links.new(tex["normal"].outputs["Color"], nmap.inputs["Color"])
        links.new(nmap.outputs["Normal"], bsdf.inputs["Normal"])

    if "opacity" in tex:
        links.new(tex["opacity"].outputs["Color"], _socket(bsdf, SOCKETS["opacity"]))
        _set_alpha_blend(mat)

    if "emission" in tex:
        sock = _socket(bsdf, SOCKETS["emission"])
        if sock is not None:
            links.new(tex["emission"].outputs["Color"], sock)
        strength = bsdf.inputs.get("Emission Strength")
        if strength is not None:
            strength.default_value = 1.0

    return mat, missing


def _separate_rgb(nodes, links, color, location):
    """Split a colour into R, G, B outputs. Uses Separate Color (3.3+), else Separate RGB."""
    try:
        sep = nodes.new("ShaderNodeSeparateColor")
        outs = (sep.outputs["Red"], sep.outputs["Green"], sep.outputs["Blue"])
    except RuntimeError:
        sep = nodes.new("ShaderNodeSeparateRGB")
        outs = (sep.outputs["R"], sep.outputs["G"], sep.outputs["B"])
    links.new(color, sep.inputs[0])
    sep.label = "ORM"
    sep.name = "GL_orm_split"
    sep.location = location
    return outs


def _multiply_node(nodes, links, a, b):
    """Multiply two colours. Uses the 3.4+ Mix node, else the legacy MixRGB node."""
    try:
        mix = nodes.new("ShaderNodeMix")
        mix.data_type = "RGBA"
        mix.blend_type = "MULTIPLY"
        mix.inputs[0].default_value = 1.0
        links.new(a, mix.inputs[6])
        links.new(b, mix.inputs[7])
        result = mix.outputs[2]
    except RuntimeError:
        mix = nodes.new("ShaderNodeMixRGB")
        mix.blend_type = "MULTIPLY"
        mix.inputs["Fac"].default_value = 1.0
        links.new(a, mix.inputs["Color1"])
        links.new(b, mix.inputs["Color2"])
        result = mix.outputs["Color"]
    mix.label = "Albedo x AO"
    mix.location = (-300, 360)
    return result


def _set_alpha_blend(mat):
    if hasattr(mat, "surface_render_method"):  # 4.2+ EEVEE Next
        mat.surface_render_method = "DITHERED"
    elif hasattr(mat, "blend_method"):
        mat.blend_method = "HASHED"


def assign(mat, objects):
    count = 0
    for obj in objects:
        if obj.type not in {"MESH", "CURVE", "SURFACE", "META", "FONT"}:
            continue
        if obj.data.materials:
            obj.data.materials[0] = mat
        else:
            obj.data.materials.append(mat)
        count += 1
    return count


def import_preset(path=None, assign_to_selection=True, multiply_ao=True):
    """Read the preset, build the material, optionally assign it. Returns the material."""
    preset = read_preset(path)
    mat, missing = build_material(preset, multiply_ao=multiply_ao)
    if assign_to_selection and bpy.context.selected_objects:
        assign(mat, bpy.context.selected_objects)
    for p in missing:
        print("GL Injector: texture not found: " + p)
    return mat


# --------------------------------------------------------------------------- #
#  UI
# --------------------------------------------------------------------------- #

class GLINJ_OT_import_preset(bpy.types.Operator):
    """Build a Principled BSDF material from the GL Map Packer preset"""
    bl_idname = "gl_injector.import_preset"
    bl_label = "Import GL Map Packer preset"
    bl_options = {"REGISTER", "UNDO"}

    filepath: StringProperty(name="Preset", subtype="FILE_PATH", default="")
    assign_to_selection: BoolProperty(name="Assign to selection", default=True)
    multiply_ao: BoolProperty(name="Multiply AO into Base Color", default=True)

    def execute(self, context):
        try:
            preset = read_preset(self.filepath or None)
            mat, missing = build_material(preset, multiply_ao=self.multiply_ao)
        except Exception as exc:  # report every failure in the UI
            self.report({"ERROR"}, str(exc))
            return {"CANCELLED"}
        count = assign(mat, context.selected_objects) if self.assign_to_selection else 0
        if missing:
            self.report({"WARNING"}, "{} built, {} texture(s) not found (see console)".format(mat.name, len(missing)))
            for p in missing:
                print("GL Injector: texture not found: " + p)
        else:
            self.report({"INFO"}, "{} built, assigned to {} object(s)".format(mat.name, count))
        return {"FINISHED"}


class GLINJ_PT_panel(bpy.types.Panel):
    bl_label = "GL Map Packer"
    bl_idname = "GLINJ_PT_panel"
    bl_space_type = "VIEW_3D"
    bl_region_type = "UI"
    bl_category = "GL Injector"

    def draw(self, context):
        settings = context.scene.gl_injector
        col = self.layout.column()
        col.prop(settings, "filepath", text="")
        col.label(text="Empty uses the %TEMP% preset", icon="INFO")
        col.prop(settings, "assign_to_selection")
        col.prop(settings, "multiply_ao")
        op = col.operator(GLINJ_OT_import_preset.bl_idname, text="Import preset", icon="MATERIAL")
        op.filepath = settings.filepath
        op.assign_to_selection = settings.assign_to_selection
        op.multiply_ao = settings.multiply_ao


class GLINJ_Settings(bpy.types.PropertyGroup):
    filepath: StringProperty(name="Preset", subtype="FILE_PATH", default="")
    assign_to_selection: BoolProperty(name="Assign to selection", default=True)
    multiply_ao: BoolProperty(name="Multiply AO into Base Color", default=True)


CLASSES = (GLINJ_Settings, GLINJ_OT_import_preset, GLINJ_PT_panel)


def register():
    for cls in CLASSES:
        bpy.utils.register_class(cls)
    bpy.types.Scene.gl_injector = bpy.props.PointerProperty(type=GLINJ_Settings)


def unregister():
    del bpy.types.Scene.gl_injector
    for cls in reversed(CLASSES):
        bpy.utils.unregister_class(cls)


if __name__ == "__main__":
    register()
