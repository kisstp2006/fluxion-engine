# SPDX-License-Identifier: MIT OR Apache-2.0
# Renders a room the 3D renderer's light-from-everywhere tests describe in Blender Cycles, as the references their
# light is compared with: blender --background --factory-startup --python cycles-rooms.py -- scene.json picture.bin
# The scene is in the tests' space (y up); boxes are matte (a diffuse colour, and what they give off in nits), lit by
# a sun (lux), a sky of one radiance (nits), point lights (lumens) and rectangles (lumens, one side). The picture is linear light in nits,
# four floats a pixel, the top row first; light bounces as often as the scene says, none for the light straight from
# the lights and the sky alone.
import json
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
bounces = described["bounces"]
scene.cycles.max_bounces = bounces
scene.cycles.diffuse_bounces = bounces
scene.cycles.glossy_bounces = bounces
scene.cycles.transmission_bounces = 0
scene.cycles.volume_bounces = 0
scene.cycles.transparent_max_bounces = 0
scene.cycles.sample_clamp_direct = 0
scene.cycles.sample_clamp_indirect = 0
scene.cycles.blur_glossy = 0
scene.cycles.caustics_reflective = False
scene.cycles.caustics_refractive = False
scene.cycles.seed = 1
scene.render.resolution_x = described["width"]
scene.render.resolution_y = described["height"]
scene.render.resolution_percentage = 100
scene.render.film_transparent = False
scene.view_settings.view_transform = "Standard"
scene.view_settings.look = "None"
scene.view_settings.exposure = 0
scene.view_settings.gamma = 1

world = bpy.data.worlds.new("sky")
world.use_nodes = True
background = world.node_tree.nodes["Background"]
background.inputs["Color"].default_value = (1, 1, 1, 1)
background.inputs["Strength"].default_value = described["sky"]
scene.world = world

camera = bpy.data.cameras.new("camera")
camera.sensor_fit = "VERTICAL"
camera.angle_y = described["field_of_view"]
camera.clip_start = 0.05
camera.clip_end = 1000
camera_object = bpy.data.objects.new("camera", camera)
camera_object.location = blender_place(described["camera"])
camera_object.rotation_euler = blender_place(described["forward"]).to_track_quat("-Z", "Y").to_euler()
scene.collection.objects.link(camera_object)
scene.camera = camera_object

for index, box in enumerate(described["boxes"]):
    low = Vector(box["low"])
    high = Vector(box["high"])
    middle = (low + high) / 2
    size = high - low
    bpy.ops.mesh.primitive_cube_add(size=1, location=blender_place(middle))
    cube = bpy.context.active_object
    cube.scale = (size.x, size.z, size.y)
    material = bpy.data.materials.new(f"material {index}")
    material.use_nodes = True
    nodes = material.node_tree.nodes
    links = material.node_tree.links
    nodes.clear()
    output = nodes.new("ShaderNodeOutputMaterial")
    diffuse = nodes.new("ShaderNodeBsdfDiffuse")
    diffuse.inputs["Color"].default_value = (*box["colour"], 1)
    diffuse.inputs["Roughness"].default_value = 0
    shader = diffuse.outputs["BSDF"]
    if max(box["emission"]) > 0:
        emission = nodes.new("ShaderNodeEmission")
        emission.inputs["Color"].default_value = (*box["emission"], 1)
        emission.inputs["Strength"].default_value = 1
        both = nodes.new("ShaderNodeAddShader")
        links.new(shader, both.inputs[0])
        links.new(emission.outputs["Emission"], both.inputs[1])
        shader = both.outputs["Shader"]
    links.new(shader, output.inputs["Surface"])
    cube.data.materials.append(material)

for index, lamp in enumerate(described["lights"]):
    kind = lamp["kind"]
    light = bpy.data.lights.new(f"light {index}", type=kind)
    light.energy = lamp["power"]
    light.color = (1, 1, 1)
    if kind == "SUN":
        light.angle = lamp["angle"]
    elif kind == "POINT":
        light.shadow_soft_size = lamp["width"]
    elif kind == "AREA":
        light.shape = "RECTANGLE"
        light.size = lamp["width"]
        light.size_y = lamp["height"]
    light_object = bpy.data.objects.new(f"light {index}", light)
    light_object.location = blender_place(lamp["place"])
    light_object.rotation_euler = blender_place(lamp["forward"]).to_track_quat("-Z", "Y").to_euler()
    light_object.visible_camera = False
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
