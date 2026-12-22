"""Render representative generated GLBs, using Blender Workbench.

blender -b --factory-startup --python Tools/previews/china_high_speed.py -- OUTPUT
Writes individual PNGs, for visual review. Not a package generator.
"""
import sys
from pathlib import Path

import bpy
from mathutils import Vector

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "Tools/assets"))
from china_high_speed import ROSTER, MAGLEVS

output = Path(sys.argv[sys.argv.index("--") + 1])
output.mkdir(parents=True, exist_ok=True)
representatives = {}
for name, family, *_ in ROSTER:
    representatives.setdefault(family, name)
models = [(name, "end") for name in representatives.values()]
models += [("CRH2E-NG", "car"), ("CR400AF-AE", "car"), ("CR400AF", "pan")]
models += [(spec[0], "end") for spec in MAGLEVS]
for name, role in models:
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete(use_global=False)
    asset = "cn-" + name.lower() + "-" + role
    bpy.ops.import_scene.gltf(filepath=str(ROOT / "Assets/StreamingAssets/Packages/core.vehicles-china/assets" / asset / "model.glb"))
    scene = bpy.context.scene
    scene.render.engine = "BLENDER_WORKBENCH"
    scene.display.shading.light = "STUDIO"
    scene.display.shading.studio_light = "paint.sl"
    scene.display.shading.color_type = "MATERIAL"
    scene.display.shading.show_shadows = True
    scene.display.shading.show_cavity = True
    scene.display.shading.cavity_type = "BOTH"
    scene.display.shading.background_type = "WORLD"
    scene.world.color = (.055, .065, .085)
    scene.view_settings.view_transform = "Standard"
    scene.render.resolution_x = 800
    scene.render.resolution_y = 360
    scene.render.resolution_percentage = 100
    bpy.ops.object.camera_add(location=(28, -22, 16))
    camera = bpy.context.object
    camera.rotation_euler = (Vector((0, 0, 1.8)) - camera.location).to_track_quat("-Z", "Y").to_euler()
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = 35
    scene.camera = camera
    scene.render.filepath = str(output / (asset + ".png"))
    bpy.ops.render.render(write_still=True)
print(f"Rendered {len(models)} representative models to {output}")
