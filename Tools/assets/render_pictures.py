"""Renders the HUD's pictures and glyphs into core.pictures (issues #468, #469).

    blender -b --factory-startup --python Tools/assets/render_pictures.py -- [--only KEY ...] [--previews FOLDER] [--list]

Writes Assets/StreamingAssets/Packages/core.pictures: its manifest and
pictures/<kind>/<key>.png for the dock's categories and tabs, the managers,
the advisors, three lenses and the glyphs (docs/ASSETS.md, "Pictures to
make"). Each picture is a small scene, composed from the core packages' own
models (imported from their model.glb, so the pictures follow the art when
it changes) and a few plain solids, rendered by Blender's Workbench engine
on a transparent background: the dock, managers, advisors and lenses in a
three-quarter view at 256 pixels, the glyphs flat and seen from above at 64
pixels (shown at 16 to 32), each with a dark rim so it reads on the dark and
the high-contrast ground. The assets named in asset_pictures.py (the airport parts, the airport vehicles, some
aircraft; issue #1431) get a picture of their own, picture.png in their folder, seen from the side they are served from.

--only renders just the pictures whose key starts with one of the given
prefixes (glyph/, dock/transport/rail); --previews also writes each glyph at
16, 24 and 32 pixels on both grounds into FOLDER, for a look at their
legibility; --list prints the keys.

Needs Blender (4.2 or later; made with 5.3) and nothing else. It is not one
of the byte-stable generators check_generated.py runs: a new Blender may
shade a pixel differently, so regenerate and commit the pictures when a
scene or a model they show changes. Tools/ci/check_pictures.py (plain Python) compares the hashes of the models each
picture imported, kept in pictures-sources.json, and names the pictures to render again. Run one Blender at a time. Original
work, MIT like the rest of the repository.
"""

import argparse
import math
import os
import struct
import sys
import tempfile
import zlib

import bpy
import bmesh
import numpy as np
from mathutils import Vector

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
from europe_starter import REPO, write_metas  # noqa: E402
import glyph_shapes  # noqa: E402
import pictures_sources  # noqa: E402
import asset_pictures  # noqa: E402
from glyph_shapes import ACCENT, DANGER, INFO, INK, ON, RIM, circle_points, rounded_rect  # noqa: E402,F401

PACKAGES = os.path.join(REPO, "Assets", "StreamingAssets", "Packages")
PACKAGE_ID = "core.pictures"
OUT = os.path.join(PACKAGES, PACKAGE_ID)

MANIFEST = """# The pictures of the game's interface, shipped as a package like any mod (issues #468, #469):
# the dock's categories and tabs, the managers, the advisors, a few lenses and the glyphs.
# Rendered by Tools/assets/render_pictures.py in Blender: change the script, not these files.
# A later package that ships a picture of the same id replaces it (docs/ASSETS.md, "Pictures").
id = "core.pictures"
name = "Interface pictures"
description = "The pictures of the build dock, the managers, the advisors and the map modes, and the small glyphs of the buttons."
author = "OpenSquare"
version = "1.0.0"
game = ">=0.1"
category = "other"
"""

PICTURE_SIZE = 256  # dock, managers, advisors, lenses
GLYPH_SIZES = ((16, 1.0), (24, 1.25), (64, 2.0))  # glyph sizes made and their rims, in pixels (64 is shown at 32)
GLYPH_RENDER = 768  # one render a glyph, a multiple of four times each size
SUPERSAMPLE = 4     # each size is made at 4x and scaled down, so its edges and rim are clean


# ---------------------------------------------------------------- colours

def srgb(hex_colour):
    """A colour written as the HUD writes it (0xRRGGBB, sRGB) as Blender's linear RGBA."""
    out = []
    for shift in (16, 8, 0):
        c = ((hex_colour >> shift) & 0xFF) / 255.0
        out.append(c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4)
    return (out[0], out[1], out[2], 1.0)


# The HUD's text colour (Common.uss); the glyphs' own tokens are in glyph_shapes.py.
TEXT = 0xE9EFF3

# Plain solids in the dock pictures: the core models' own colours (lowpoly.MATERIALS) where they exist.
GRASS = 0x7FA05A
GRASS_DARK = 0x5E8444
ASPHALT = 0x4A4E54
PAVING = 0xB9B4AA
MARKING = 0xF2F0EA
BALLAST = 0x8C8478
RAIL = 0x9AA0A6
SLEEPER = 0x6B5643
WATER = 0x4F8FC0
SOIL = 0x9A7B55
CONCRETE = 0xA8A69F
STEEL = 0xA0A6AC
GOLD = 0xE8B830
PAPER = 0xF3EFE4


# ---------------------------------------------------------------- scene

def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    _materials.clear()
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.image_settings.color_depth = "8"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    scene.display_settings.display_device = "sRGB"
    scene.display.render_aa = "32"
    shading = scene.display.shading
    shading.color_type = "MATERIAL"
    shading.light = "STUDIO"
    shading.studio_light = "paint.sl"  # the brightest of Blender's own, a soft light from the front
    shading.show_shadows = True
    shading.shadow_intensity = 0.35
    scene.display.light_direction = (-0.45, -0.55, 0.70)
    scene.display.shadow_shift = 0.1
    shading.show_cavity = True
    shading.cavity_type = "WORLD"
    shading.cavity_ridge_factor = 0.6
    shading.cavity_valley_factor = 0.8
    shading.show_object_outline = True
    shading.object_outline_color = srgb(0x1A2630)[:3]
    shading.show_specular_highlight = False
    return scene


_materials = {}


def material(colour):
    """A material of one colour (0xRRGGBB), shared by every solid of that colour."""
    m = _materials.get(colour)
    if m is None:
        m = bpy.data.materials.new("c%06X" % colour)
        m.diffuse_color = srgb(colour)
        m.roughness = 1.0
        _materials[colour] = m
    return m


def _object(name, mesh, colour):
    obj = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(obj)
    if colour is not None:
        obj.data.materials.append(material(colour))
    return obj


def _from_bmesh(name, bm, colour):
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    return _object(name, mesh, colour)


def box(colour, size, at=(0, 0, 0), rot=0.0):
    """A box of size (x, y, z), standing on at (its base centre), turned rot degrees about Z."""
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    bmesh.ops.scale(bm, vec=Vector(size), verts=bm.verts)
    bmesh.ops.translate(bm, vec=Vector((0, 0, size[2] / 2)), verts=bm.verts)
    obj = _from_bmesh("box", bm, colour)
    obj.location = at
    obj.rotation_euler = (0, 0, math.radians(rot))
    return obj


def cylinder(colour, radius, height, at=(0, 0, 0), sides=24, rot=(0, 0, 0), radius2=None):
    """A cylinder (or a cone with radius2) standing on at; rot in degrees."""
    bm = bmesh.new()
    bmesh.ops.create_cone(bm, cap_ends=True, segments=sides, radius1=radius,
                          radius2=radius if radius2 is None else radius2, depth=height)
    bmesh.ops.translate(bm, vec=Vector((0, 0, height / 2)), verts=bm.verts)
    obj = _from_bmesh("cylinder", bm, colour)
    obj.location = at
    obj.rotation_euler = tuple(math.radians(a) for a in rot)
    return obj


def sphere(colour, radius, at=(0, 0, 0), scale=(1, 1, 1)):
    bm = bmesh.new()
    bmesh.ops.create_icosphere(bm, subdivisions=2, radius=radius)
    obj = _from_bmesh("sphere", bm, colour)
    obj.location = at
    obj.scale = scale
    return obj


def prism(colour, points, height, z=0.0):
    """An upright prism over a polygon of (x, y) points (any winding, convex or not)."""
    bm = bmesh.new()
    verts = [bm.verts.new((x, y, z)) for x, y in points]
    face = bm.faces.new(verts)
    bmesh.ops.recalc_face_normals(bm, faces=[face])
    if face.normal.z < 0:
        face.normal_flip()
    if height > 0:
        ext = bmesh.ops.extrude_face_region(bm, geom=[face])
        moved = [g for g in ext["geom"] if isinstance(g, bmesh.types.BMVert)]
        bmesh.ops.translate(bm, vec=Vector((0, 0, height)), verts=moved)
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return _from_bmesh("prism", bm, colour)


def beam(colour, a, b, width, height=None):
    """A square bar from point a to point b (3D), width across, for rails, cables and pipes."""
    a, b = Vector(a), Vector(b)
    d = b - a
    length = d.length
    obj = box(colour, (width, length, height or width), (0, 0, 0))
    # box stands on its base: move its centre to the bar's start, then point +Y along d
    for v in obj.data.vertices:
        v.co.z -= (height or width) / 2
        v.co.y += length / 2
    obj.location = a
    obj.rotation_mode = "QUATERNION"
    obj.rotation_quaternion = Vector((0, 1, 0)).rotation_difference(d.normalized())
    return obj


_imported = {}
_used_models = []  # 'package/asset' of every model a picture imports, for pictures-sources.json (#1036)


def model(package, asset, at=(0, 0, 0), rot=0.0, scale=1.0, mirror=True):
    """
    A core model, from its model.glb, standing at `at` and turned rot degrees about Z. Mirrored in X as the game
    draws it (glTF is right-handed, the game's axes left-handed), so a picture shows what the player sees.
    mirror=False keeps the model's own sides, which are the game's too: negating X into left-handed axes keeps a
    vehicle's right on its right, so an asset's own picture must not be mirrored again (issue #1431).
    """
    path = os.path.join(PACKAGES, package, "assets", asset, "model.glb")
    _used_models.append(package + "/" + asset)
    before = set(bpy.context.scene.objects)
    bpy.ops.import_scene.gltf(filepath=path)
    added = [o for o in bpy.context.scene.objects if o not in before]
    root = bpy.data.objects.new(asset, None)
    bpy.context.scene.collection.objects.link(root)
    for o in added:
        if o.parent is None:
            o.parent = root
        if o.type == "MESH":
            for slot in o.material_slots:
                _workbench_colour(slot.material)
    root.scale = (-scale if mirror else scale, scale, scale)
    root.location = tuple(at) + (0.0,) * (3 - len(at))
    root.rotation_euler = (0, 0, math.radians(rot))
    return root


def _workbench_colour(mat):
    """The glTF material's base colour as Workbench's colour, so the model keeps its own colours."""
    if mat is None:
        return
    if mat.use_nodes:
        for node in mat.node_tree.nodes:
            if node.type == "BSDF_PRINCIPLED":
                mat.diffuse_color = tuple(node.inputs["Base Color"].default_value)
                break
    mat.roughness = 1.0
    mat.metallic = 0.0


def ground(colour, w, d, at=(0, 0, 0), thickness=0.4):
    """A slab whose top is at z = at.z: the patch a picture stands on."""
    return box(colour, (w, d, thickness), (at[0], at[1], at[2] - thickness))


# ---------------------------------------------------------------- cameras and rendering

def _mesh_points():
    deps = bpy.context.evaluated_depsgraph_get()
    pts = []
    for obj in bpy.context.scene.objects:
        if obj.type != "MESH":
            continue
        ev = obj.evaluated_get(deps)
        mw = ev.matrix_world
        for v in ev.data.vertices:
            pts.append(mw @ v.co)
    return pts


def camera_three_quarter(azimuth=35.0, elevation=30.0, margin=0.06, look=None):
    """An orthographic camera looking at the scene's front (-Y in Blender) from the right and above, framed to fit."""
    scene = bpy.context.scene
    cam_data = bpy.data.cameras.new("camera")
    cam_data.type = "ORTHO"
    cam = bpy.data.objects.new("camera", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    az, el = math.radians(azimuth), math.radians(elevation)
    direction = Vector((math.sin(az) * math.cos(el), -math.cos(az) * math.cos(el), math.sin(el)))
    cam.location = direction * 200.0
    cam.rotation_mode = "QUATERNION"
    cam.rotation_quaternion = (-direction).to_track_quat("-Z", "Y")
    bpy.context.view_layer.update()
    inv = cam.matrix_world.inverted()
    pts = [inv @ p for p in _mesh_points()]
    xs = [p.x for p in pts]
    ys = [p.y for p in pts]
    w, h = max(xs) - min(xs), max(ys) - min(ys)
    cx, cy = (max(xs) + min(xs)) / 2, (max(ys) + min(ys)) / 2
    side = max(w, h) * (1 + 2 * margin)
    cam_data.ortho_scale = side
    cam_data.shift_x = cx / side
    cam_data.shift_y = cy / side
    cam_data.clip_end = 1000.0
    return cam


def camera_top(extent=24.0):
    """An orthographic camera looking straight down on a square `extent` wide: the glyphs' canvas."""
    scene = bpy.context.scene
    cam_data = bpy.data.cameras.new("camera")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = extent
    cam = bpy.data.objects.new("camera", cam_data)
    scene.collection.objects.link(cam)
    scene.camera = cam
    cam.location = (0, 0, 50)
    cam.rotation_euler = (0, 0, 0)
    cam_data.clip_end = 100.0
    return cam


def render(size):
    """Renders the scene at size x size and returns it as an RGBA float array (sRGB, straight alpha), top row first."""
    scene = bpy.context.scene
    scene.render.resolution_x = scene.render.resolution_y = size
    scene.render.resolution_percentage = 100
    path = os.path.join(tempfile.gettempdir(), "opensquare-picture.png")
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)
    img = bpy.data.images.load(path, check_existing=False)
    img.colorspace_settings.name = "Non-Color"
    px = np.array(img.pixels[:], dtype=np.float32).reshape(size, size, 4)[::-1]
    bpy.data.images.remove(img)
    return px


# ---------------------------------------------------------------- pixels

def downscale(px, factor):
    """Box-filters by factor, averaging colour by alpha so edges keep their colour."""
    h, w = px.shape[0] // factor, px.shape[1] // factor
    blocks = px[:h * factor, :w * factor].reshape(h, factor, w, factor, 4)
    a = blocks[..., 3:4]
    rgb = (blocks[..., :3] * a).sum(axis=(1, 3))
    asum = a.sum(axis=(1, 3))
    out = np.zeros((h, w, 4), dtype=np.float32)
    out[..., :3] = np.where(asum > 0, rgb / np.maximum(asum, 1e-6), 0)
    out[..., 3] = asum[..., 0] / (factor * factor)
    return out


def dilate(alpha, radius):
    """The alpha grown by a disc of radius pixels (max over the disc)."""
    out = alpha.copy()
    r = int(math.ceil(radius))
    h, w = alpha.shape
    padded = np.pad(alpha, r)
    for dy in range(-r, r + 1):
        for dx in range(-r, r + 1):
            if dx * dx + dy * dy > radius * radius:
                continue
            out = np.maximum(out, padded[r + dy:r + dy + h, r + dx:r + dx + w])
    return out


def with_rim(px, radius, colour=RIM, opacity=0.92):
    """Puts a rim of colour under the picture, radius pixels wide, so light shapes read on any ground."""
    rim_a = dilate(px[..., 3], radius) * opacity
    rim = np.array(srgb_bytes(colour), dtype=np.float32) / 255.0
    a = px[..., 3:4]
    out = np.zeros_like(px)
    out_a = a[..., 0] + rim_a * (1 - a[..., 0])
    out[..., :3] = np.where(out_a[..., None] > 0,
                            (px[..., :3] * a + rim * rim_a[..., None] * (1 - a)) / np.maximum(out_a[..., None], 1e-6), 0)
    out[..., 3] = out_a
    return out


def srgb_bytes(hex_colour):
    return ((hex_colour >> 16) & 0xFF, (hex_colour >> 8) & 0xFF, hex_colour & 0xFF)


def write_png(path, px):
    """Writes an RGBA float array (top row first) as an 8-bit PNG, deterministically."""
    data = np.clip(np.round(px * 255.0), 0, 255).astype(np.uint8)
    data[data[..., 3] == 0] = 0  # no stray colour where nothing is drawn: smaller files, same picture
    h, w = data.shape[:2]
    raw = b"".join(b"\x00" + data[y].tobytes() for y in range(h))

    def chunk(kind, body):
        return struct.pack(">I", len(body)) + kind + body + struct.pack(">I", zlib.crc32(kind + body) & 0xFFFFFFFF)

    png = b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", w, h, 8, 6, 0, 0, 0)) \
        + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b"")
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "wb") as f:
        f.write(png)


# ---------------------------------------------------------------- glyphs: flat shapes on a 24-unit canvas, y up

class Canvas:
    """Draws a glyph's shapes (glyph_shapes.py) in order, each a hair above the last, on a 24 x 24 canvas centred on the origin."""

    STROKE = glyph_shapes.W

    def __init__(self):
        self.z = 0.0

    def _layer(self):
        self.z += 0.01
        return self.z

    def poly(self, points, colour=INK):
        prism(colour, points, 0.004, z=self._layer())

    def disc(self, cx, cy, r, colour=INK, sides=48):
        self.poly(circle_points(cx, cy, r, r, sides), colour)

    def ellipse(self, cx, cy, rx, ry, colour=INK, sides=48):
        self.poly(circle_points(cx, cy, rx, ry, sides), colour)

    def stroke(self, points, width=None, colour=INK, closed=False):
        """A line through the points, with round ends and joins."""
        width = width or self.STROKE
        z = self._layer()
        pts = list(points) + ([points[0]] if closed else [])
        for (x0, y0), (x1, y1) in zip(pts, pts[1:]):
            dx, dy = x1 - x0, y1 - y0
            length = math.hypot(dx, dy)
            if length == 0:
                continue
            nx, ny = -dy / length * width / 2, dx / length * width / 2
            prism(colour, [(x0 + nx, y0 + ny), (x1 + nx, y1 + ny), (x1 - nx, y1 - ny), (x0 - nx, y0 - ny)], 0.004, z=z)
        for x, y in pts:
            prism(colour, circle_points(x, y, width / 2, width / 2, 20), 0.004, z=z)

    def arc(self, cx, cy, r, a0, a1, width=None, colour=INK):
        """An arc from angle a0 to a1 (degrees, counter-clockwise when a1 > a0)."""
        steps = max(8, int(abs(a1 - a0) / 6))
        pts = [(cx + r * math.cos(math.radians(a0 + (a1 - a0) * i / steps)),
                cy + r * math.sin(math.radians(a0 + (a1 - a0) * i / steps))) for i in range(steps + 1)]
        self.stroke(pts, width, colour)
        return pts

    def ring(self, cx, cy, r, width=None, colour=INK):
        self.stroke(circle_points(cx, cy, r, r, 64), width, colour, closed=True)

    def rect(self, x0, y0, x1, y1, colour=INK, radius=0.0):
        self.poly(rounded_rect(x0, y0, x1, y1, radius), colour)

    def bang(self, cx, cy, height, colour=RIM, width=2.8):
        """An exclamation mark centred on (cx, cy)."""
        top, dot = cy + height / 2, cy - height / 2 + width / 2
        self.stroke([(cx, top - width / 2), (cx, dot + width * 1.25)], width, colour)
        self.disc(cx, dot, width * 0.58, colour)


# ---------------------------------------------------------------- the pictures

PICTURES = {}  # key -> (kind of render, builder)


def picture(*keys):
    def register(fn):
        for key in keys:
            PICTURES[key] = ("picture", fn)
        return fn
    return register


for _name, _builder in glyph_shapes.GLYPHS.items():
    PICTURES["glyph/" + _name] = ("glyph", _builder)


def _asset_builder(key):
    package, asset, azimuth, elevation = asset_pictures.view(key)

    def build():
        model(package, asset, mirror=False)
        return {"azimuth": azimuth, "elevation": elevation}
    return build


for _key in asset_pictures.keys():
    PICTURES[_key] = ("picture", _asset_builder(_key))


# ---------------------------------------------------------------- scenes: patches of ground with core models

EU = "core.europe-"


def m(pack, asset, at=(0, 0, 0), rot=0.0, scale=1.0):
    return model(EU + pack, asset, at, rot, scale)


def road(length, width=7.0, at=(0, 0), along_x=True, markings=True, kerb=2.0):
    """A street along X (or Y): asphalt, centre dashes and pavements."""
    x, y = at
    if along_x:
        ground(PAVING, length, width + 2 * kerb, (x, y, 0.0), 0.3)
        ground(ASPHALT, length, width, (x, y, 0.15), 0.3)
        if markings:
            n = int(length // 4)
            for i in range(n):
                box(MARKING, (2.0, 0.25, 0.02), (x - length / 2 + 2 + i * 4, y, 0.15))
    else:
        ground(PAVING, width + 2 * kerb, length, (x, y, 0.0), 0.3)
        ground(ASPHALT, width, length, (x, y, 0.15), 0.3)
        if markings:
            n = int(length // 4)
            for i in range(n):
                box(MARKING, (0.25, 2.0, 0.02), (x, y - length / 2 + 2 + i * 4, 0.15))


def track(length, at=(0, 0), z=0.0, gauge=1.435, ballast=True, along_x=True, slope=0.0):
    """A railway track along X: ballast, sleepers and two rails."""
    x, y = at
    if ballast:
        box(BALLAST, (length, 3.2, 0.3), (x, y, z - 0.3)) if along_x else box(BALLAST, (3.2, length, 0.3), (x, y, z - 0.3))
    n = int(length / 0.9)
    for i in range(n):
        p = -length / 2 + 0.45 + i * 0.9
        box(SLEEPER, (0.25, 2.5, 0.12), (x + p, y, z)) if along_x else box(SLEEPER, (2.5, 0.25, 0.12), (x, y + p, z))
    for side in (-gauge / 2, gauge / 2):
        if along_x:
            box(RAIL, (length, 0.12, 0.16), (x, y + side, z + 0.12))
        else:
            box(RAIL, (0.12, length, 0.16), (x + side, y, z + 0.12))


def tree(at, kind="tree-plane", pack="starter", rot=0.0):
    return m(pack, kind, at, rot)



# ---------------------------------------------------------------- the dock: categories

@picture("dock/roads")
def p_roads():
    road(28, at=(0, 0))
    road(20, at=(0, -11), along_x=False, markings=False)
    m("vehicles", "hatchback", (-5, -1.8, 0.15), 90)
    m("vehicles", "city-bus", (6, 1.8, 0.15), -90)
    m("starter", "street-lamp-column", (-10, 5.2, 0.3))
    tree((9, -6), "tree-lime", "city")


@picture("dock/transport")
def p_transport():
    road(30, at=(0, 0), markings=False)
    track(30, at=(0, 2.0), z=0.15, ballast=False)
    m("vehicles", "tram", (-3, 2.0, 0.15), 90)
    m("vehicles", "city-bus", (5, -2.0, 0.15), 90)
    return {"azimuth": 30, "elevation": 32}


@picture("dock/zones")
def p_zones():
    for (x, y, colour) in ((-8, 8, 0x4CAF50), (8, 8, 0xFFC107), (-8, -8, 0x3F7FBF), (8, -8, 0x4CAF50)):
        ground(colour, 15.6, 15.6, (x, y, 0.0), 0.4)
    m("starter", "steep-roof-house", (-8, 10, 0), 0)
    m("city", "kiosk", (8, 8, 0), 0)
    m("city", "workshop", (-8, -8, 0), 0)
    m("starter", "nordic-wooden-house", (8, -8, 0), 0)


@picture("dock/utilities")
def p_utilities():
    ground(GRASS, 20, 14, (0, 0, 0))
    m("starter", "pylon-132kv", (-3, 2, 0))
    y = -4.6
    for colour, radius in PIPES[:4]:
        cylinder(colour, radius, 20, (-10, y, radius), sides=16, rot=(0, 90, 0))
        y -= 1.2


@picture("dock/services")
def p_services():
    ground(PAVING, 24, 24, (0, 0, 0))
    m("services", "fire-station-small", (0, 3, 0))
    m("vehicles", "fire-engine", (5, -8, 0), 75)


@picture("dock/landscape")
def p_landscape():
    hill()
    tree((-6, 4, 3.2), "tree-spruce")
    tree((3, 6, 2.6), "tree-spruce")
    tree((7, -4, 0.8), "tree-plane")
    tree((-8, -6, 1.0), "tree-birch")


def hill():
    ground(GRASS, 30, 30, (0, 0, 0))
    for r, h, colour in ((13, 1.2, GRASS), (10, 2.2, GRASS_DARK), (6.5, 3.2, GRASS), (3.5, 4.0, 0x8A8F7A)):
        cylinder(colour, r, h, (0, 2, 0), sides=10)


@picture("dock/more")
def p_more():
    ground(PAVING, 26, 26, (0, 0, 0))
    m("city", "town-hall", (0, 2, 0))
    m("city", "statue", (7, -9, 0))
    m("city", "tree-lime", (-9, -8, 0))


# ---------------------------------------------------------------- the dock: transport tabs

@picture("dock/transport/rail")
def p_rail():
    ground(GRASS, 22, 8, (0, 0, -0.2))
    track(22, at=(0, 0), z=0.0)
    m("vehicles", "electric-locomotive", (0, 0, 0.28), 90)
    return {"azimuth": 22, "elevation": 26}


@picture("dock/transport/metro-and-light-rail")
def p_metro():
    ground(PAVING, 30, 22, (0, 0, 0))
    m("transit", "metro-entrance", (-5, 4, 0))
    track(30, at=(0, -6), z=0.0, ballast=True)
    m("vehicles", "metro-car", (3, -6, 0.28), 90)


@picture("dock/transport/trams")
def p_trams():
    road(30, at=(0, 0), markings=False)
    track(30, at=(0, 0), z=0.15, ballast=False)
    m("vehicles", "tram", (0, 0, 0.15), 90)
    return {"azimuth": 22, "elevation": 26}


@picture("dock/transport/buses")
def p_buses():
    road(22, at=(0, 0))
    m("vehicles", "city-bus", (0, -1.8, 0.15), 90)
    m("starter", "bus-shelter", (2, -6.8, 0.3), 0)


@picture("dock/transport/individual")
def p_individual():
    road(11, at=(0, 0), markings=False, kerb=1.6)
    m("vehicles", "taxi", (-1.2, -1.6, 0.15), 90)
    m("vehicles", "bicycle", (1.5, 2.2, 0.15), 90)
    m("people", "rider-commuter", (1.5, 2.2, 0.15), 90)


@picture("dock/transport/air")
def p_air():
    ground(0x8E9196, 50, 50, (0, 0, 0))
    m("vehicles", "narrow-body-airliner", (0, 0, 0), 60)


@picture("dock/transport/water")
def p_water():
    ground(WATER, 120, 50, (0, 0, 0))
    m("vehicles", "ro-pax-ferry", (0, 0, -1.0), 70)


@picture("dock/transport/cable-cars")
def p_cable():
    top = 6.0
    beam(0x2A2E33, (-9, 0, top - 1.5), (9, 0, top + 1.5), 0.16)
    m("transit", "gondola-cabin", (0, 0, top), 90)
    return {"azimuth": 30, "elevation": 18}


@picture("dock/transport/funiculars")
def p_funicular(car="funicular-car-hill", pack="transit"):
    slope = 20.0
    run = 26.0
    rise = run * math.tan(math.radians(slope))
    # a hillside: a slab whose top climbs from 0 to rise along X
    hillside = prism(GRASS, [(-run / 2, -5), (run / 2, -5), (run / 2, 5), (-run / 2, 5)], 1.0, z=-1.0)
    for v in hillside.data.vertices:
        if v.co.z > -0.5:
            v.co.z = (v.co.x + run / 2) * rise / run
    before = set(bpy.context.scene.objects)
    track(run / math.cos(math.radians(slope)), at=(0, 0), z=0.0)
    incline = bpy.data.objects.new("incline", None)
    bpy.context.scene.collection.objects.link(incline)
    for o in set(bpy.context.scene.objects) - before:
        if o is not incline:
            o.parent = incline
    m(pack, car, (0, 0, 0.3), 90).parent = incline
    incline.location = (0, 0, rise / 2 + 0.05)
    incline.rotation_euler = (0, -math.radians(slope), 0)
    return {"azimuth": 25, "elevation": 22}


# ---------------------------------------------------------------- the dock: utility tabs

@picture("dock/utilities/electricity")
def p_electricity():
    ground(GRASS, 22, 16, (0, 0, 0))
    m("starter", "pylon-400kv", (-4, 2, 0))
    m("starter", "compact-substation", (6, -4, 0), 20)


@picture("dock/utilities/water")
def p_water_utility():
    ground(GRASS, 18, 18, (0, 0, 0))
    m("starter", "water-tower", (-2, 2, 0))
    m("underground", "fire-hydrant-pillar", (6, -6, 0))


@picture("dock/utilities/sewage")
def p_sewage():
    # a cut through the street: the sewer, and the shaft up to its manhole
    ground(SOIL, 10, 3.6, (0, 1.2, -0.3), 3.2)
    ground(GRASS, 10, 3.6, (0, 1.2, 0), 0.3)
    cylinder(PIPES[1][0], 0.9, 10, (-5, -0.6, -2.4), sides=20, rot=(0, 90, 0))
    cylinder(CONCRETE, 0.75, 2.4, (1.5, -0.6, -2.0), sides=20)
    cylinder(0x3C4650, 0.85, 0.12, (1.5, -0.6, 0.0), sides=20)
    return {"azimuth": 30, "elevation": 28}


@picture("dock/utilities/storm")
def p_storm():
    ground(GRASS, 24, 12, (0, 5, 0))
    ground(WATER, 24, 12, (0, -7, -0.6), 0.4)
    m("utilities", "storm-outfall", (0, 0, 0))


@picture("dock/utilities/gas")
def p_gas():
    ground(GRASS, 18, 14, (0, 0, 0))
    m("utilities", "gas-regulator", (0, 1, 0))
    beam(0xE8C030, (-9, -5, 0.5), (9, -5, 0.5), 0.6)


@picture("dock/utilities/telecom")
def p_telecom():
    ground(GRASS, 10, 10, (0, 0, 0))
    m("utilities", "radio-cell-mast", (0, 0, 0))


@picture("dock/utilities/heating")
def p_heating():
    m("utilities", "heat-boiler-plant", (0, 0, 0))


# the networks' own colours on the map: water, sewage, gas, heating, telecom, power
PIPES = ((0x4F9AD8, 0.45), (0x9A7B3F, 0.6), (0xE8A23C, 0.35), (0xD7402E, 0.4), (0xB07AE0, 0.2), (0xF2C230, 0.25))


@picture("dock/utilities/parallel")
def p_parallel():
    ground(SOIL, 14, 9, (0, 0, 0), 2.0)
    y = -3.2
    for colour, radius in PIPES:
        cylinder(colour, radius, 14, (-7, y, 0.2 + radius), sides=16, rot=(0, 90, 0))
        y += 1.3
    return {"azimuth": 30, "elevation": 35}


# ---------------------------------------------------------------- the dock: the other categories' tabs

@picture("dock/roads/roads")
def p_roads_tab():
    road(26, at=(0, 0))
    m("vehicles", "saloon", (-4, -1.8, 0.15), 90)
    m("vehicles", "estate", (5, 1.8, 0.15), -90)
    return {"azimuth": 25, "elevation": 30}


@picture("dock/roads/junctions")
def p_junctions():
    road(30, at=(0, 0), markings=False)
    road(30, at=(0, 0), along_x=False, markings=False)
    ground(ASPHALT, 7, 7, (0, 0, 0.16), 0.3)
    m("city", "traffic-signal", (4.6, -4.6, 0.3), 0)
    m("vehicles", "hatchback", (-7, -1.8, 0.15), 90)
    m("vehicles", "city-bus", (1.8, 8, 0.15), 180)
    return {"azimuth": 30, "elevation": 40}


@picture("dock/roads/bridges")
def p_bridges():
    ground(WATER, 34, 16, (0, 0, -3.0), 0.4)
    ground(GRASS, 8, 16, (-15, 0, 0), 3.4)
    ground(GRASS, 8, 16, (15, 0, 0), 3.4)
    box(CONCRETE, (34, 7, 0.8), (0, 0, 0))
    for x in (-5.5, 5.5):
        box(CONCRETE, (1.4, 4, 3.6), (x, 0, -3.6))
    box(ASPHALT, (34, 6, 0.05), (0, 0, 0.8))
    m("vehicles", "hatchback", (-3, -1.4, 0.85), 90)
    return {"azimuth": 25, "elevation": 18}


@picture("dock/roads/parking")
def p_parking():
    ground(ASPHALT, 22, 16, (0, 0, 0))
    for i in range(5):
        box(MARKING, (0.2, 5, 0.02), (-8 + i * 4, 3, 0))
    m("vehicles", "hatchback", (-6, 3, 0), 0)
    m("vehicles", "estate", (2, 3, 0), 180)
    m("vehicles", "saloon", (-2, -4, 0), 90)
    return {"azimuth": 30, "elevation": 40}


@picture("dock/roads/markings")
def p_markings():
    ground(ASPHALT, 24, 16, (0, 0, 0))
    box(0xA8483C, (12, 3.4, 0.02), (6, -5.4, 0))  # a red bus lane
    box(MARKING, (24, 0.25, 0.04), (0, -3.4, 0))
    yellow, x0, x1, y0, y1 = 0xF2C230, -11, -1, -2.6, 7.2
    for a, b in (((x0, y0), (x1, y0)), ((x1, y0), (x1, y1)), ((x1, y1), (x0, y1)), ((x0, y1), (x0, y0))):
        beam(yellow, (*a, 0), (*b, 0), 0.35, 0.05)
    for k in range(-4, 5):  # the hatching of a box, both ways
        u, step = k * 2.4, []
        for t in (x0, x1):
            step.append((t, t - (x0 + x1) / 2 + u + (y0 + y1) / 2))
        lo, hi = sorted(((y0 - (step[0][1] - x0)), (y1 - (step[0][1] - x0))))
        a, b = max(x0, lo), min(x1, hi)
        if b - a > 0.5:
            c = step[0][1] - x0
            beam(yellow, (a, a + c, 0), (b, b + c, 0), 0.3, 0.04)
            beam(yellow, (a, y0 + y1 - a - c, 0), (b, y0 + y1 - b - c, 0), 0.3, 0.04)
    box(MARKING, (0.6, 9.8, 0.04), (1.6, 2.3, 0))  # the stop line, and an arrow to it
    box(MARKING, (5, 0.5, 0.04), (7.5, 2.3, 0))
    for side in (-1, 1):
        beam(MARKING, (3.4, 2.3, 0), (5.4, 2.3 + side * 1.3, 0), 0.6, 0.05)
    return {"azimuth": 20, "elevation": 48}


@picture("dock/zones/zones")
def p_zones_tab():
    for i, colour in enumerate((0x4CAF50, 0xFFC107, 0x3F7FBF)):
        ground(colour, 10, 14, (-11 + i * 11, 0, 0))
    m("starter", "steep-roof-house", (-11, 0, 0))
    m("city", "kiosk", (0, 0, 0))
    m("city", "workshop", (11, 0, 0), 0, 0.7)


@picture("dock/zones/plan")
def p_plan():
    box(PAPER, (14, 10, 0.2), (0, 0, 0))
    for (x, y, w, d, colour) in ((-3.5, 2, 6, 5, 0x4CAF50), (3, 2, 6, 5, 0xFFC107), (-3.5, -3, 6, 3.6, 0x3F7FBF), (3, -3, 6, 3.6, 0x7FA05A)):
        box(colour, (w, d, 0.1), (x, y, 0.2))
    beam(0x1A2630, (-6.5, -0.6, 0.36), (6.5, -0.6, 0.36), 0.3, 0.1)
    cylinder(0xE5604F, 0.25, 2.2, (5.8, -4.2, 0.2), sides=12, rot=(0, 30, 0))
    return {"azimuth": 25, "elevation": 50}


@picture("dock/zones/districts")
def p_districts_tab():
    return p_districts()


@picture("dock/zones/protected")
def p_protected():
    hill()
    tree((-6, 4, 3.2), "tree-spruce")
    tree((7, -4, 0.8), "tree-birch")
    m("landmarks", "ruined-abbey", (0, 0, 4.0), 20, 0.3)
    for i in range(8):
        a = i * math.pi / 4
        cylinder(0x8C6B43, 0.2, 1.4, (14 * math.cos(a), 2 + 14 * math.sin(a), 0), sides=8)
    return {"azimuth": 30, "elevation": 30}


@picture("dock/services/services")
def p_services_tab():
    ground(PAVING, 30, 26, (0, 0, 0))
    m("city", "hospital", (0, 3, 0))
    m("vehicles", "ambulance", (8, -9, 0), 75)


@picture("dock/landscape/terrain")
def p_terrain():
    hill()
    return {"azimuth": 30, "elevation": 25}


@picture("dock/landscape/waterworks")
def p_waterworks():
    ground(GRASS, 30, 8, (0, 9, 0), 2.4)
    ground(GRASS, 30, 8, (0, -9, 0), 2.4)
    box(CONCRETE, (30, 0.8, 2.6), (0, 4.6, -2.4))
    box(CONCRETE, (30, 0.8, 2.6), (0, -4.6, -2.4))
    ground(WATER, 30, 8.4, (0, 0, -0.8), 1.6)
    m("vehicles", "motor-launch", (2, 0, -0.8), 80)
    return {"azimuth": 25, "elevation": 30}


@picture("dock/landscape/props")
def p_props():
    ground(GRASS, 18, 14, (0, 0, 0))
    tree((-4, 2), "tree-plane")
    tree((5, 4), "tree-lime", "city")
    m("starter", "park-bench", (1, -3, 0), 0)
    m("starter", "street-lamp-heritage", (-5, -4, 0))
    m("starter", "litter-bin", (4, -3.6, 0))


@picture("dock/landscape/geology")
def p_geology():
    ground(SOIL, 14, 10, (0, 0, -0.5), 3.0)
    ground(0x8A8F7A, 14, 10, (0, 0, -2.0), 1.5)
    ground(GRASS, 14, 10, (0, 0, 0), 0.5)
    for (x, y, z, r, colour) in ((-3, -5.1, -2.5, 0.7, 0x5AA9E6), (1, -5.1, -1.6, 0.5, 0xB07AE0), (4, -5.1, -2.8, 0.8, 0x2A2E33)):
        sphere(colour, r, (x, y, z))
    m("workplaces", "mine-headframe", (3, 2, 0), 0, 0.4)
    return {"azimuth": 25, "elevation": 22}


@picture("dock/landscape/paving")
def p_paving():
    ground(GRASS, 20, 16, (0, 0, 0))
    box(CONCRETE, (13, 9, 0.2), (-2.5, 2.5, 0.0))
    for ix in range(6):
        for iy in range(4):
            box(PAVING if (ix + iy) % 2 else 0xC98F6B, (1.95, 1.95, 0.12), (-7.6 + ix * 2.05, -0.6 + iy * 2.05, 0.2))
    beam(PAVING, (-10, -5.5, 0.06), (0, -5.5, 0.06), 2.2, 0.14)
    beam(PAVING, (0, -5.5, 0.06), (10, -1.5, 0.06), 2.2, 0.14)
    m("starter", "park-bench", (-5, 4.5, 0.3), 0)
    tree((7.5, 4.5), "tree-plane")
    return {"azimuth": 25, "elevation": 40}


@picture("dock/more/city")
def p_city():
    ground(PAVING, 30, 26, (0, 0, 0))
    m("city", "town-hall", (0, 2, 0))
    m("city", "fountain", (0, -9, 0))


@picture("dock/more/politics")
def p_politics_tab():
    return a_politics()


@picture("dock/more/underground")
def p_underground():
    ground(GRASS, 14, 9, (0, 0, 0), 0.4)
    ground(SOIL, 14, 9, (0, 0, -0.4), 5.0)
    for i, (colour, radius) in enumerate(PIPES[:4]):
        cylinder(colour, radius, 14, (-7, -4.6, -1.2 - i * 1.0), sides=16, rot=(0, 90, 0))
    m("transit", "metro-entrance", (2, 2, 0), 0, 0.6)
    return {"azimuth": 30, "elevation": 22}


@picture("dock/more/disasters")
def p_disasters():
    ground(PAVING, 12, 10, (0, 0, 0))
    m("services", "warning-siren", (-2, 1, 0))
    m("vehicles", "fire-engine", (3, -2, 0), 70)


@picture("dock/more/scenario")
def p_scenario():
    cylinder(GOLD, 1.4, 0.4, (0, 0, 0), sides=24)
    cylinder(GOLD, 0.35, 1.6, (0, 0, 0.4), sides=12)
    profile = ((0.5, 0.0), (1.4, 0.4), (1.7, 1.2), (1.8, 2.2))
    for (r0, z0), (r1, z1) in zip(profile, profile[1:]):
        cylinder(GOLD, r0, z1 - z0, (0, 0, 2.0 + z0), sides=24, radius2=r1)
    return {"azimuth": 20, "elevation": 15}


@picture("dock/more/camera")
def p_camera():
    box(0x2A2E33, (2.4, 1.4, 1.6), (0, 0, 0))
    cylinder(0x3C4650, 0.55, 0.9, (0, -0.7, 0.8), sides=24, rot=(90, 0, 0))
    cylinder(0x5AA9E6, 0.4, 0.1, (0, -1.55, 0.8), sides=24, rot=(90, 0, 0))
    box(0x3C4650, (0.7, 0.4, 0.3), (-0.6, 0, 1.6))
    return {"azimuth": 30, "elevation": 18}


@picture("dock/more/plugins")
def p_plugins():
    box(0xC8A878, (2, 2, 2), (0, 0, 0))
    box(0xA88858, (2.02, 0.4, 2.02), (0, 0, 0))
    box(0xC8A878, (1.4, 1.4, 1.4), (2.0, -1.0, 0), 25)
    return {"azimuth": 30, "elevation": 30}


# ---------------------------------------------------------------- the dock: the transport tabs' sections

@picture("dock/transport/rail/heavy")
def s_heavy():
    ground(GRASS, 26, 8, (0, 0, -0.2))
    track(26, at=(0, 0), z=0.0)
    m("vehicles", "commuter-train-car", (0, 0, 0.28), 90)
    return {"azimuth": 22, "elevation": 26}


@picture("dock/transport/rail/high-speed")
def s_high_speed():
    ground(GRASS, 26, 8, (0, 0, -0.2))
    track(26, at=(0, 0), z=0.0)
    m("vehicles", "high-speed-power-car", (0, 0, 0.28), 90)
    return {"azimuth": 22, "elevation": 26}


@picture("dock/transport/rail/freight")
def s_freight():
    ground(GRASS, 34, 8, (0, 0, -0.2))
    track(34, at=(0, 0), z=0.0)
    m("vehicles", "container-wagon", (-7, 0, 0.28), 90)
    m("vehicles", "tank-wagon", (8, 0, 0.28), 90)
    return {"azimuth": 22, "elevation": 26}


@picture("dock/transport/rail/shuttles")
def s_shuttles():
    # Car shuttles (#1197): a shuttle carrier at the platform, cars queueing in the terminal's lane beside it.
    ground(GRASS, 34, 14, (0, 0, -0.2))
    ground(ASPHALT, 34, 5, (0, -5.5, 0.0), 0.2)
    track(34, at=(0, 0), z=0.0)
    model("core.vehicles-channel-tunnel", "ct-pax-sd-carrier", (0, 0, 0.28), 90)
    m("vehicles", "hatchback", (-9, -5.5, 0.0), 90)
    m("vehicles", "hatchback", (-3, -5.5, 0.0), 90)
    return {"azimuth": 22, "elevation": 26}


@picture("dock/transport/rail/future")
def s_future():
    ground(GRASS, 30, 8, (0, 0, -0.2))
    for x in (-10, 0, 10):
        box(CONCRETE, (1.2, 2.0, 3.0), (x, 0, 0))
    box(CONCRETE, (30, 2.4, 0.6), (0, 0, 3.0))
    cylinder(0xE7E2D8, 1.4, 22, (-11, 0, 4.6), sides=24, rot=(0, 90, 0))
    sphere(0xE7E2D8, 1.4, (11, 0, 4.6), (2.2, 1, 1))
    box(0x2A2E33, (14, 0.05, 0.5), (-2, -1.38, 4.8))
    return {"azimuth": 25, "elevation": 22}


@picture("dock/transport/metro-and-light-rail/metro")
def s_metro():
    return p_metro()


@picture("dock/transport/metro-and-light-rail/light-rail")
def s_light_rail():
    ground(PAVING, 30, 10, (0, 0, 0))
    ground(GRASS, 30, 4, (0, 0, 0.05), 0.1)
    track(30, at=(0, 0), z=0.15, ballast=False)
    m("vehicles", "tram", (0, 0, 0.15), 90)
    m("transit", "tram-stop", (-2, -4, 0), 0)
    return {"azimuth": 22, "elevation": 26}


@picture("dock/transport/metro-and-light-rail/monorail")
def s_monorail():
    ground(GRASS, 30, 8, (0, 0, 0))
    m("transit", "monorail-station", (0, 0, 0))
    return {"azimuth": 25, "elevation": 22}


@picture("dock/transport/trams/trams")
def s_trams():
    return p_trams()


@picture("dock/transport/trams/trolleybuses")
def s_trolleybuses():
    road(26, at=(0, 0), markings=False)
    m("vehicles", "trolleybus", (0, -1.8, 0.15), 90)
    for y in (-1.2, -2.4):
        beam(0x2A2E33, (-13, y, 4.2), (13, y, 4.2), 0.06)
    m("catenary", "trolleybus-bracket-pole", (-8, -6.6, 0.3), 0)
    return {"azimuth": 22, "elevation": 26}


@picture("dock/transport/buses/buses")
def s_buses():
    return p_buses()


@picture("dock/transport/buses/brt")
def s_brt():
    road(30, at=(0, 0), markings=False)
    box(0xC0453A, (30, 3.4, 0.02), (0, -1.8, 0.15))
    m("vehicles", "articulated-bus", (0, -1.8, 0.17), 90)
    m("transit", "bus-brt-station", (0, -7, 0.3), 0)
    return {"azimuth": 22, "elevation": 28}


@picture("dock/transport/buses/coaches")
def s_coaches():
    road(22, at=(0, 0))
    m("vehicles", "coach", (0, -1.8, 0.15), 90)
    return {"azimuth": 22, "elevation": 26}


@picture("dock/transport/individual/parking")
def s_ind_parking():
    return p_parking()


@picture("dock/transport/individual/sharing")
def s_sharing():
    ground(PAVING, 14, 10, (0, 0, 0))
    m("transit", "bike-share-dock", (-2, 1, 0))
    m("vehicles", "bicycle", (3, -2, 0), 60)


@picture("dock/transport/individual/taxis")
def s_taxis():
    road(16, at=(0, 0), markings=False, kerb=1.6)
    m("vehicles", "taxi", (-3, -1.6, 0.15), 90)
    m("vehicles", "robotaxi", (4, 1.6, 0.15), -90)


@picture("dock/transport/air/airports")
def s_airports():
    return p_air()


@picture("dock/transport/air/helicopters")
def s_helicopters():
    m("airports", "heliport", (0, 0, 0))
    m("vehicles", "helicopter", (0, 0, 0.5), 30)


@picture("dock/transport/air/seaplanes")
def s_seaplanes():
    ground(WATER, 24, 20, (0, 0, 0))
    m("vehicles", "floatplane", (0, 0, 0), 30)


@picture("dock/transport/air/tours")
def s_tours():
    ground(GRASS, 30, 30, (0, 0, 0))
    m("vehicles", "hot-air-balloon", (0, 0, 2))
    return {"azimuth": 25, "elevation": 18}


@picture("dock/transport/water/ferries")
def s_ferries():
    return p_water()


@picture("dock/transport/water/cargo")
def s_cargo():
    ground(WATER, 140, 60, (0, -15, 0))
    ground(CONCRETE, 140, 16, (0, 28, 1.5), 2.0)
    m("vehicles", "container-feeder", (0, 8, -1.0), 90)
    m("ports", "container-crane", (-20, 28, 1.5), 0)


@picture("dock/transport/water/cruise")
def s_cruise():
    ground(WATER, 200, 80, (0, 0, 0))
    m("vehicles", "cruise-ship-small", (0, 0, -1.0), 70)


@picture("dock/transport/cable-cars/cable-cars")
def s_cable_cars():
    return p_cable()


@picture("dock/transport/cable-cars/ski")
def s_ski():
    snow = 0xF2F4F6
    ground(snow, 30, 30, (0, 0, 0))
    for r, h, colour in ((13, 1.2, snow), (10, 2.2, 0xE2E8EE), (6.5, 3.2, snow), (3.5, 4.0, 0xD8DEE4)):
        cylinder(colour, r, h, (0, 2, 0), sides=10)
    m("transit", "ski-lift-tower", (-3, -6, 1.0))
    tree((-9, 4, 1.0), "tree-spruce")
    tree((7, -6, 0.8), "tree-spruce")
    tree((8, 6, 1.0), "tree-spruce")
    return {"azimuth": 30, "elevation": 25}


@picture("dock/transport/funiculars/funiculars")
def s_funiculars():
    return p_funicular()


@picture("dock/transport/funiculars/lifts")
def s_lifts():
    ground(PAVING, 10, 10, (0, 0, 0))
    m("transit", "street-lift-tower", (0, 0, 0))
    return {"azimuth": 25, "elevation": 18}


@picture("dock/transport/funiculars/rack")
def s_rack():
    return p_funicular("hill-tram", "vehicles")


# ---------------------------------------------------------------- the heliport tools (issue #1443)

def heli_path(at, heading, length=30.0, rise=7.0, width=9.0):
    """An approach path in the air: a blue ribbon that comes down to the pad, narrower there, with an arrow head."""
    a = math.radians(heading)
    along, across = Vector((math.sin(a), math.cos(a), 0)), Vector((math.cos(a), -math.sin(a), 0))
    base = Vector(at) + Vector((0, 0, 0.8))
    up = Vector((0, 0, rise / length))
    quads = [((13.0, width * 0.30), (length + 13.0, width * 0.55)), ((6.0, 0.02), (13.0, width * 0.62))]
    for (d0, w0), (d1, w1) in quads:
        bm = bmesh.new()
        p = [base + (along + up) * d + across * w for d, w in ((d0, -w0), (d1, -w1), (d1, w1), (d0, w0))]
        low = [bm.verts.new(v) for v in p]
        high = [bm.verts.new(v + Vector((0, 0, 0.35))) for v in p]
        bm.faces.new(low)
        bm.faces.new(high)
        for i in range(4):
            bm.faces.new((low[i], low[(i + 1) % 4], high[(i + 1) % 4], high[i]))
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        _from_bmesh("path", bm, 0x4FA8E0)


def heli_roof(w, d, h, colour=0xC9CED2, glass=0x4C6E86, storeys=5):
    """A plain building under a roof pad: bands of glass, a flat roof."""
    box(colour, (w, d, h), (0, 0, 0))
    step = h / storeys
    for k in range(storeys):
        box(glass, (w + 0.3, d + 0.3, step * 0.5), (0, 0, step * (k + 0.3)))


def heli_deck(z, asset="heli-pad"):
    """A roof pad: its deck on columns, the pad, and the lift and stair beside it. Returns the pad's top."""
    m("airports", "heli-deck", (0, 0, z + 1.0))
    for x in (-9, 9):
        for y in (-9, 9):
            cylinder(STEEL, 0.35, 1.0, (x, y, z))
    m("airports", asset, (0, 0, z + 1.6))
    return z + 1.7


@picture("tool/transport.heli.port.heliport-ground")
def t_heliport_ground():
    ground(GRASS, 48, 46, (8, 0, 0))
    m("airports", "heli-pad", (0, 0, 0))
    m("vehicles", "helicopter", (0, 0, 0.1), 30)
    m("airports", "heli-stand", (22, -9, 0))
    m("airports", "heli-stand", (22, 9, 0))
    m("vehicles", "helicopter", (22, 9, 0.1), 90)
    return {"elevation": 38}


@picture("tool/transport.heli.port.heliport-roof")
def t_heliport_roof():
    heli_roof(24, 24, 26)
    top = heli_deck(26)
    m("vehicles", "helicopter", (0, 0, top), 30)
    return {"elevation": 33}


@picture("tool/transport.heli.port.heliport-twin")
def t_heliport_twin():
    ground(GRASS, 74, 48, (0, -6, 0))
    for x in (-20, 20):
        m("airports", "heli-pad", (x, 3, 0))
        m("airports", "heli-stand", (x, -20, 0))
    m("vehicles", "helicopter", (-20, 3, 0.1), 30)
    m("vehicles", "helicopter", (20, -20, 0.1), 120)
    m("airports", "heli-fire-station", (0, -22, 0))
    return {"elevation": 40}


@picture("tool/transport.heli.port.vertiport")
def t_vertiport():
    ground(GRASS, 48, 46, (8, 0, 0))
    m("airports", "vertipad", (0, 0, 0))
    m("vehicles", "evtol-air-taxi", (0, 0, 6.0), 30)
    for y in (-9, 9):
        m("airports", "heli-stand", (22, y, 0))
        m("airports", "heli-charger", (30.2, y, 0), 270, 1.6)
    m("vehicles", "evtol-air-taxi", (22, -9, 0.1), 90)
    return {"elevation": 38}


@picture("tool/transport.heli.port.vertiport-roof")
def t_vertiport_roof():
    box(CONCRETE, (27, 27, 0.6), (0, 0, 0))
    for k in range(3):                                                                           # an open car park
        box(0x3A4046, (24, 24, 3.4), (0, 0, 0.6 + k * 4))
        box(0xD8D4CA, (27, 27, 1.2), (0, 0, 3.4 + k * 4))
    top = heli_deck(12.6, "vertipad")
    m("vehicles", "evtol-air-taxi", (0, 0, top), 30)
    return {"elevation": 33}


@picture("tool/transport.heli.part.pad")
def t_heli_pad():
    m("airports", "heli-pad", (0, 0, 0))
    return {"azimuth": 20, "elevation": 48}


@picture("tool/transport.heli.part.path")
def t_heli_path():
    m("airports", "heli-pad", (0, 0, 0))
    heli_path((0, 0, 0), 60)
    m("vehicles", "helicopter", (24, 13.9, 8.0), 240)
    return {"azimuth": 15, "elevation": 32}


@picture("tool/transport.heli.part.stand")
def t_heli_stand():
    ground(0xC4C1B8, 20, 20, (0, 0, 0))
    m("airports", "heli-stand", (0, 0, 0))
    m("vehicles", "helicopter", (0, 0, 0.1), 20)
    return {"elevation": 40}


@picture("tool/transport.heli.part.charger")
def t_heli_charger():
    m("airports", "heli-charger", (0, 0, 0))
    return {"azimuth": 25, "elevation": 20}


@picture("tool/transport.heli.part.fire")
def t_heli_fire():
    m("airports", "heli-fire-station", (0, 0, 0))
    return {"azimuth": 30, "elevation": 24}


# ---------------------------------------------------------------- the managers

def coins(at, count, radius=0.9):
    for i in range(count):
        cylinder(GOLD, radius, 0.28, (at[0], at[1], i * 0.3), sides=20)


@picture("manager/economy.budget")
def p_finances():
    coins((-1.6, 0.8), 6)
    coins((0.6, 1.6), 9)
    coins((1.4, -0.8), 4)
    box(0x5E9E5A, (2.6, 1.3, 0.8), (-1.8, -1.6, 0), 20)
    box(PAPER, (0.3, 1.32, 0.82), (-1.8, -1.6, 0), 20)
    return {"azimuth": 30, "elevation": 32}


@picture("manager/economy.economy")
def p_economy():
    ground(CONCRETE, 40, 30, (0, 0, 0))
    m("workplaces", "factory-chimneys", (0, 4, 0))
    m("vehicles", "rigid-lorry", (8, -10, 0), 70)


@picture("manager/politics.panel")
def p_politics():
    ground(PAVING, 34, 30, (0, 0, 0))
    m("landmarks", "town-hall-belfry", (0, 0, 0))


@picture("manager/politics.team")
def p_team():
    ground(PAVING, 3.8, 2.4, (0, 0, 0), 0.15)
    m("people", "walker-business", (-1.0, 0.3, 0), 15)
    m("people", "walker-woman-dress", (0.1, -0.3, 0), 20)
    m("people", "walker-man-casual", (1.2, 0.4, 0), 30)
    return {"azimuth": 25, "elevation": 14}


LINE_COLOURS = (0xE23B3B, 0x3B82E2, 0x37B26C)


@picture("manager/transport.lines.panel")
def p_lines():
    box(0xDDE3E8, (13, 11, 0.4), (0, 0, -0.4))
    routes = (
        ((-5.5, -3.5), (-1.5, -3.5), (1.5, -0.5), (5.5, -0.5)),
        ((-1.5, 4.0), (-1.5, -4.0)),
        ((-5.5, 2.0), (1.5, 2.0), (4.0, 4.0)),
    )
    stops = set()
    for colour, route in zip(LINE_COLOURS, routes):
        for (x0, y0), (x1, y1) in zip(route, route[1:]):
            beam(colour, (x0, y0, 0.0), (x1, y1, 0.0), 0.7, 0.5)
            cylinder(colour, 0.35, 0.5, (x1, y1, 0), sides=12)
        stops.update((route[0], route[-1]))
    stops.update(((-1.5, 2.0), (-1.5, -3.5)))
    for x, y in sorted(stops):
        cylinder(0x1A2630, 0.85, 0.7, (x, y, 0), sides=20)
        cylinder(0xFFFFFF, 0.6, 0.75, (x, y, 0), sides=20)
    return {"azimuth": 25, "elevation": 45}


@picture("manager/statistics")
def p_statistics():
    box(0xDDE3E8, (9, 4, 0.3), (0, 0, -0.3))
    for i, (h, colour) in enumerate(((2.5, 0x5AA9E6), (4.0, 0xF2B544), (3.2, 0x4FC3A1), (6.0, 0xE5604F))):
        box(colour, (1.5, 1.5, h), (-3.15 + i * 2.1, 0, 0))
    return {"azimuth": 25, "elevation": 25}


DISTRICTS = (0x8E6BBF, 0x4DB6AC, 0xF2A65A)


@picture("manager/planning.districts")
def p_districts():
    ground(DISTRICTS[0], 20, 14, (-10, 7, 0))
    ground(DISTRICTS[1], 20, 14, (10, 7, 0))
    ground(DISTRICTS[2], 40, 14, (0, -7, 0))
    for a, b in (((-20, 0), (20, 0)), ((0, 0), (0, 14))):
        beam(PAPER, (a[0], a[1], 0.3), (b[0], b[1], 0.3), 0.6, 0.6)
    m("starter", "steep-roof-house", (-10, 7, 0))
    m("starter", "nordic-wooden-house", (10, 7, 0))
    m("starter", "terraced-houses", (0, -7, 0))


@picture("manager/emergency")
def p_emergency():
    ground(PAVING, 12, 10, (0, 0, 0))
    m("services", "warning-siren", (-3, 2, 0))
    m("vehicles", "ambulance", (2, -1, 0), 70)


@picture("manager/notifications")
def p_news():
    bell_3d(GOLD)
    return {"azimuth": 20, "elevation": 18}


def bell_3d(colour):
    profile = ((2.6, 0.0), (2.4, 0.5), (1.9, 1.3), (1.7, 2.6), (1.4, 3.4), (0.8, 3.8), (0.0, 3.9))
    for (r0, z0), (r1, z1) in zip(profile, profile[1:]):
        cylinder(colour, r0, z1 - z0, (0, 0, z0), sides=24, radius2=r1)
    cylinder(colour, 0.35, 0.6, (0, 0, 3.8), sides=12)
    sphere(0xB88A20, 0.55, (0, 0, -0.35))


# ---------------------------------------------------------------- the advisors: one person for each area

def advisor(person, plinth):
    """A person on a round plinth of the area's colour; the area's token goes on their left (+X)."""
    cylinder(plinth, 1.25, 0.25, (0, 0, -0.25), sides=32)
    m("people", person, (-0.35, 0.1, 0), 25)
    return {"azimuth": 25, "elevation": 12}


@picture("advisor/general")
def a_general():
    view = advisor("walker-woman-trousers", 0x93A8B8)
    cylinder(0xC8CDD2, 0.04, 1.9, (0.7, 0.3, 0), sides=8)
    box(0x5AA9E6, (0.04, 0.7, 0.45), (0.7, 0.65, 1.4))
    return view


@picture("advisor/finance")
def a_finance():
    view = advisor("walker-business", 0xF2B544)
    for i in range(5):
        cylinder(GOLD, 0.28, 0.09, (0.6, -0.2, i * 0.1), sides=16)
    for i in range(3):
        cylinder(GOLD, 0.28, 0.09, (0.75, 0.45, i * 0.1), sides=16)
    return view


@picture("advisor/planning")
def a_planning():
    view = advisor("walker-man-tall", 0x8E6BBF)
    m("starter", "steep-roof-house", (0.75, 0.3, 0), 20, 0.09)
    return view


@picture("advisor/transport")
def a_transport():
    view = advisor("walker-backpack", 0x5AA9E6)
    m("starter", "bus-stop-pole", (0.7, 0.3, 0), 20, 0.6)
    return view


@picture("advisor/utilities")
def a_utilities():
    view = advisor("walker-man-coat", 0x4F9AD8)
    beam(PIPES[0][0], (0.4, -0.6, 0.18), (0.4, 0.9, 0.18), 0.36)
    cylinder(0x6E7C88, 0.05, 0.5, (0.4, 0.15, 0.3), sides=8)
    cylinder(DANGER, 0.22, 0.06, (0.4, 0.15, 0.8), sides=16)
    return view


@picture("advisor/services")
def a_services():
    view = advisor("walker-woman-dress", 0xE5604F)
    box(PAPER, (0.7, 0.7, 0.7), (0.75, 0.1, 0), 20)
    box(DANGER, (0.2, 0.72, 0.55), (0.75, 0.1, 0.075), 20)
    box(DANGER, (0.55, 0.72, 0.2), (0.75, 0.1, 0.25), 20)
    return view


@picture("advisor/politics")
def a_politics():
    view = advisor("walker-woman-short", 0xB48EE0)
    box(0x3B6FB6, (0.7, 0.6, 0.75), (0.7, 0.2, 0), 15)
    box(0x1A2630, (0.06, 0.35, 0.02), (0.7, 0.2, 0.75), 15)
    box(PAPER, (0.03, 0.25, 0.25), (0.7, 0.2, 0.7), 15)
    return view


@picture("advisor/environment")
def a_environment():
    view = advisor("walker-teen", 0x4FC3A1)
    m("starter", "tree-birch", (0.75, 0.3, 0), 0, 0.13)
    return view


@picture("advisor/citizens")
def a_citizens():
    cylinder(0xE58BB5, 1.4, 0.25, (0, 0, -0.25), sides=32)
    m("people", "walker-pushchair", (-0.6, 0.2, 0), 25)
    m("people", "walker-child", (0.7, -0.2, 0), 25)
    m("people", "walker-older-stick", (0.5, 0.9, 0), 30)
    return {"azimuth": 25, "elevation": 14}


# ---------------------------------------------------------------- lenses that a colour map alone does not say

# Their ramps, as LensTaxonomy has them.
TRAFFIC = (0x2E9E4F, 0xF2C230, 0xD7302E)
ZONING = (0x4CAF50, 0xFFC107, 0x3F7FBF)
LAND_VALUE = (0x2B4C7E, 0xE8D44D, 0xD7402E)


@picture("lens/traffic")
def l_traffic():
    ground(0xC9CCC8, 40, 40, (0, 0, 0), 0.3)
    for i, colour in enumerate(TRAFFIC):  # an east-west street, free-flowing to jammed
        box(colour, (40 / 3, 7, 0.2), (-40 / 3 + i * 40 / 3, -4, 0))
    for i, colour in enumerate((TRAFFIC[2], TRAFFIC[1])):  # a side street, jammed near the junction
        box(colour, (7, 12, 0.2), (8, 20 - 6 - i * 12, 0.01))
    m("vehicles", "hatchback", (12, -5.8, 0.2), 90)
    m("vehicles", "saloon", (4, -5.8, 0.2), 90)
    m("vehicles", "estate", (-3, -2.2, 0.2), -90)
    m("vehicles", "city-bus", (6.2, 6, 0.2), 0)


@picture("lens/zoning")
def l_zoning():
    plots = ((ZONING[0], "starter", "steep-roof-house"), (ZONING[0], "starter", "nordic-wooden-house"),
             (ZONING[1], "city", "kiosk"), (ZONING[1], None, None), (ZONING[2], "city", "workshop"), (ZONING[0], None, None))
    for i, (colour, pack, asset) in enumerate(plots):
        x, y = -10 + (i % 3) * 10, 6 - (i // 3) * 12
        ground(colour, 9.4, 11.4, (x, y, 0))
        if asset:
            m(pack, asset, (x, y, 0), 0, 0.6)
    return {"azimuth": 30, "elevation": 40}


@picture("lens/landvalue")
def l_landvalue():
    for i in range(5):
        t = i / 4
        x = -16 + i * 8
        ground(mix(LAND_VALUE, t), 7.6, 14, (x, 0, 0))
        box(0xE7E2D8, (5, 6, 3 + 10 * t * t), (x, 1, 0))
    return {"azimuth": 30, "elevation": 32}


def mix(ramp, t):
    """A colour along a three-stop ramp, t from 0 to 1."""
    seg = min(int(t * 2), 1)
    u = t * 2 - seg
    a, b = ramp[seg], ramp[seg + 1]
    out = 0
    for shift in (16, 8, 0):
        ca, cb = (a >> shift) & 0xFF, (b >> shift) & 0xFF
        out |= int(round(ca + (cb - ca) * u)) << shift
    return out


# ---------------------------------------------------------------- making them

def make_glyph(builder):
    """
    The glyph at each size it ships in: {16: px, 24: px, 64: px}. One render at 768 pixels, box-filtered down to
    four times each size, a rim put round it there (1 pixel at 16, 1.25 at 24, 2 at 64, so 1 at 32), then down again.
    """
    reset()
    shading = bpy.context.scene.display.shading
    shading.light = "FLAT"
    shading.show_shadows = False
    shading.show_cavity = False
    shading.show_object_outline = False
    builder(Canvas())
    camera_top(24.0)
    big = render(GLYPH_RENDER)
    out = {}
    for size, rim in GLYPH_SIZES:
        px = downscale(big, GLYPH_RENDER // (size * SUPERSAMPLE))
        px = with_rim(px, rim * SUPERSAMPLE)
        out[size] = downscale(px, SUPERSAMPLE)
    return out


def glyph_files(name, sizes):
    """The files of a glyph: pictures/glyph/<name>.png at 64, and the small sizes in 16/ and 24/, each blown up
    with no smoothing to the 64 pixels a picture must have at least (16 x 4, 24 x 3), so the game draws them
    pixel for pixel at their own size."""
    files = {os.path.join(OUT, "pictures", "glyph", name + ".png"): sizes[64]}
    for size in (16, 24):
        k = -(-64 // size)
        files[os.path.join(OUT, "pictures", "glyph", str(size), name + ".png")] = np.repeat(np.repeat(sizes[size], k, axis=0), k, axis=1)
    return files


def make_picture(builder):
    reset()
    view = builder() or {}
    camera_three_quarter(**view)
    big = render(PICTURE_SIZE * 2)
    big[..., :3] = big[..., :3] ** 0.8  # Workbench's studio light is dim: lift the mid-tones
    big = with_rim(big, 2.0, 0x1A2630, 0.55)
    return downscale(big, 2)


def composite(px, ground):
    g = np.array(srgb_bytes(ground), dtype=np.float32) / 255.0
    a = px[..., 3:4]
    return px[..., :3] * a + g * (1 - a)


def tint(px, colour):
    """The picture multiplied by a colour, as the game tints a glyph by the button's text colour."""
    out = px.copy()
    out[..., :3] *= np.array(srgb_bytes(colour), dtype=np.float32) / 255.0
    return out


# Where a glyph shows: the panel with the HUD's text, the high-contrast theme's black with white, and an accent
# button with dark text.
PREVIEW_GROUNDS = ((0x1B2A37, TEXT), (0x000000, 0xFFFFFF), (ACCENT, 0x1A2630))


def preview_sheets(glyphs, folder, per_sheet=24, columns=2):
    """Every glyph as the game draws it at 16, 24 and 32 pixels on each ground, shown at 2x, a few dozen to a sheet."""
    sizes = (16, 24, 32)
    cell = 36
    width = cell * len(sizes) * len(PREVIEW_GROUNDS)
    names = sorted(glyphs)
    paths = []
    for start in range(0, len(names), per_sheet):
        chunk = names[start:start + per_sheet]
        rows = -(-len(chunk) // columns)
        sheet = np.zeros((cell * rows, (width + cell // 2) * columns, 3), dtype=np.float32)
        for i, name in enumerate(chunk):
            gx, gy = (i % columns) * (width + cell // 2), (i // columns) * cell
            for gi, (ground, ink) in enumerate(PREVIEW_GROUNDS):
                for si, size in enumerate(sizes):
                    x0 = gx + (gi * len(sizes) + si) * cell
                    sheet[gy:gy + cell, x0:x0 + cell] = np.array(srgb_bytes(ground), dtype=np.float32) / 255.0
                    px = glyphs[name][size] if size in glyphs[name] else downscale(glyphs[name][64], 2)
                    if name not in glyph_shapes.COLOURED:
                        px = tint(px, ink)
                    off = (cell - size) // 2
                    sheet[gy + off:gy + off + size, x0 + off:x0 + off + size] = composite(px, ground)
        sheet = np.repeat(np.repeat(sheet, 2, axis=0), 2, axis=1)
        rgba = np.concatenate([sheet, np.ones(sheet.shape[:2] + (1,), dtype=np.float32)], axis=2)
        path = os.path.join(folder, "glyphs-%02d.png" % (start // per_sheet + 1))
        write_png(path, rgba)
        paths.append((path, chunk))
    return paths


def remove_stale(written):
    """Deletes the pictures (and their .meta files and emptied folders) a full run no longer makes."""
    root = os.path.join(OUT, "pictures")
    keep = {os.path.normcase(os.path.abspath(p)) for p in written}
    for folder, dirs, names in os.walk(root, topdown=False):
        for name in names:
            path = os.path.join(folder, name)
            target = path[:-len(".meta")] if name.endswith(".meta") else path
            if target.endswith(".png") and os.path.normcase(os.path.abspath(target)) not in keep:
                os.remove(path)
                print("removed " + os.path.relpath(path, OUT))
        if folder != root and not os.listdir(folder):
            os.rmdir(folder)
            if os.path.exists(folder + ".meta"):
                os.remove(folder + ".meta")


def main():
    argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    ap = argparse.ArgumentParser(prog="render_pictures.py", description=__doc__.splitlines()[0])
    ap.add_argument("--only", nargs="+", metavar="KEY", help="render only the pictures whose key starts with one of these")
    ap.add_argument("--previews", metavar="FOLDER", help="also write sheets of the glyphs at 16, 24 and 32 pixels on each ground here")
    ap.add_argument("--list", action="store_true", help="print the keys and stop")
    args = ap.parse_args(argv)

    keys = sorted(k for k in PICTURES if not args.only or any(k.startswith(p) for p in args.only))
    if args.list:
        print("\n".join(keys))
        return

    os.makedirs(OUT, exist_ok=True)
    with open(os.path.join(OUT, "manifest.toml"), "w", encoding="utf-8", newline="\n") as f:
        f.write(MANIFEST)

    made_glyphs = {}
    written = []
    sources = pictures_sources.load()
    if not args.only:
        sources["pictures"] = {}
    for key in keys:
        kind, builder = PICTURES[key]
        del _used_models[:]
        if kind == "glyph":
            name = key[len("glyph/"):]
            made_glyphs[name] = make_glyph(builder)
            files = glyph_files(name, made_glyphs[name])
        else:
            files = {pictures_sources.picture_path(key): make_picture(builder)}
        sources["pictures"][key] = pictures_sources.entry(_used_models)
        for path, px in files.items():
            write_png(path, px)
            written.append(path)
        print("rendered %s (%d bytes)" % (key, sum(os.path.getsize(p) for p in files)))

    if not args.only:
        remove_stale(written)

    if args.previews and made_glyphs:
        os.makedirs(args.previews, exist_ok=True)
        for path, names in preview_sheets(made_glyphs, args.previews):
            print("previews in %s: %s" % (path, " ".join(names)))

    pictures_sources.save(sources)
    write_metas(OUT)
    for package in sorted({k.split("/")[1] for k in keys if k.startswith(asset_pictures.KEY)}):
        write_metas(os.path.join(PACKAGES, package))


# Blender runs this file as a script; it is not a plain-Python generator (see the docstring).
main()
