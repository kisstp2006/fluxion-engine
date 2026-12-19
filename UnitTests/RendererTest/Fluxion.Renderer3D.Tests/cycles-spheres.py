# SPDX-License-Identifier: MIT OR Apache-2.0
# Renders a scene the 3D renderer's tests describe in Blender Cycles, as the references its material spheres are
# compared with: blender --background --factory-startup --python cycles-spheres.py -- scene.json picture.bin
# The scene is in the tests' space (y up, the camera looking along -z); the picture is linear light, four floats a
# pixel, the top row first. Only light straight from the lights is drawn: the renderer does not bounce light yet.
import json
import math
import struct
import sys

import bpy
from mathutils import Vector

arguments = sys.argv[sys.argv.index("--") + 1:]
with open(arguments[0], encoding="utf-8") as file:
    described = json.load(file)


def blender_place(place):
    """The tests' (x, y, z), y up, in Blender's z-up space."""
    return Vector((place[0], -place[2], place[1]))


bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.device = "CPU"
scene.cycles.samples = described["samples"]
scene.cycles.use_adaptive_sampling = False
scene.cycles.use_denoising = False
scene.cycles.max_bounces = 0
scene.cycles.seed = 1
scene.render.resolution_x = described["width"]
scene.render.resolution_y = described["height"]
scene.render.resolution_percentage = 100
scene.render.film_transparent = False
scene.view_settings.view_transform = "Standard"
scene.view_settings.look = "None"
scene.view_settings.exposure = 0
scene.view_settings.gamma = 1

world = bpy.data.worlds.new("black")
world.use_nodes = True
world.node_tree.nodes["Background"].inputs["Strength"].default_value = 0
scene.world = world

camera = bpy.data.cameras.new("camera")
camera.sensor_fit = "VERTICAL"
camera.angle_y = described["field_of_view"]
camera.clip_start = 0.05
camera.clip_end = 100
camera_object = bpy.data.objects.new("camera", camera)
camera_object.location = blender_place(described["camera"])
camera_object.rotation_euler = (math.pi / 2, 0, 0)
scene.collection.objects.link(camera_object)
scene.camera = camera_object

for index, ball in enumerate(described["spheres"]):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=128, ring_count=64, radius=ball["radius"], location=blender_place(ball["place"]))
    sphere = bpy.context.active_object
    bpy.ops.object.shade_smooth()
    material = bpy.data.materials.new(f"material {index}")
    material.use_nodes = True
    principled = material.node_tree.nodes["Principled BSDF"]
    inputs = principled.inputs
    inputs["Base Color"].default_value = (*ball["colour"], 1)
    inputs["Metallic"].default_value = ball["metallic"]
    inputs["Roughness"].default_value = ball["roughness"]
    inputs["IOR"].default_value = ball["ior"]
    inputs["Coat Weight"].default_value = ball["coat"]
    inputs["Coat Roughness"].default_value = ball["coat_roughness"]
    inputs["Coat IOR"].default_value = 1.5
    inputs["Sheen Weight"].default_value = 1 if max(ball["sheen"]) > 0 else 0
    inputs["Sheen Tint"].default_value = (*ball["sheen"], 1)
    inputs["Sheen Roughness"].default_value = ball["sheen_roughness"]
    sphere.data.materials.append(material)

for index, lamp in enumerate(described["lights"]):
    kind = lamp["kind"]
    light = bpy.data.lights.new(f"light {index}", type=kind)
    light.energy = lamp["power"]
    light.color = lamp["colour"]
    if kind == "SUN":
        light.angle = lamp["angle"]
    elif kind == "POINT":
        light.shadow_soft_size = lamp["radius"]
    elif kind == "AREA":
        light.shape = "RECTANGLE"
        light.size = lamp["width"]
        light.size_y = lamp["height"]
    light_object = bpy.data.objects.new(f"light {index}", light)
    light_object.location = blender_place(lamp["place"])
    forward = blender_place(lamp["forward"])
    light_object.rotation_euler = forward.to_track_quat("-Z", "Y").to_euler()
    scene.collection.objects.link(light_object)

scene.render.image_settings.file_format = "OPEN_EXR"
scene.render.image_settings.color_depth = "32"
scene.render.filepath = arguments[1] + ".exr"
bpy.ops.render.render(write_still=True)

picture = bpy.data.images.load(arguments[1] + ".exr")
width, height = picture.size
pixels = list(picture.pixels)
with open(arguments[1], "wb") as file:
    for row in range(height - 1, -1, -1):
        start = row * width * 4
        file.write(struct.pack(f"<{width * 4}f", *pixels[start:start + width * 4]))
