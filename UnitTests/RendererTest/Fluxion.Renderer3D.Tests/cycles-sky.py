# SPDX-License-Identifier: MIT OR Apache-2.0
# Renders a scene the 3D renderer's sky tests describe in Blender Cycles under its Sky Texture (Nishita's multiple
# scattering sky, its sun disc on, all of it as strong as the scene says: the night's moonlit sky is the day's sky turned
# down), as the reference the sky is compared with:
#   blender --background --factory-startup --python cycles-sky.py -- scene.json picture.bin
# The scene is in the tests' space (y up); the picture is linear light, four floats a pixel, the top row first. Only
# light from the sky, the sun and the ground is drawn, with no shadows from the spheres, which the renderer does not
# cast from the sky. Beside the picture goes a second file, picture.bin.json: what the sun and the sky give a
# horizontal surface (the light's irradiance in Cycles' units, three colours each), from a white diffuse plane seen from above.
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
scene.cycles.max_bounces = 4
# No clamping: the indirect light off the sunlit ground is brighter than the default clamp of ten.
scene.cycles.sample_clamp_direct = 0
scene.cycles.sample_clamp_indirect = 0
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
nodes = world.node_tree.nodes
for node in list(nodes):
    nodes.remove(node)
sky = nodes.new("ShaderNodeTexSky")
sky.sky_type = "MULTIPLE_SCATTERING"
sky.sun_disc = True
sky.sun_size = described["sun_size"]
sky.sun_intensity = 1.0
sky.sun_elevation = math.radians(described["elevation"])
sky.sun_rotation = described["rotation"]
sky.altitude = described["altitude"]
sky.ground_albedo = described["ground_albedo"]
background = nodes.new("ShaderNodeBackground")
background.inputs["Strength"].default_value = described["strength"]
output = nodes.new("ShaderNodeOutputWorld")
world.node_tree.links.new(sky.outputs[0], background.inputs[0])
world.node_tree.links.new(background.outputs[0], output.inputs[0])
scene.world = world

camera = bpy.data.cameras.new("camera")
camera.sensor_fit = "VERTICAL"
camera.angle_y = described["field_of_view"]
camera.clip_start = 0.05
camera.clip_end = 100000
camera_object = bpy.data.objects.new("camera", camera)
camera_object.location = blender_place(described["camera"])
# Looking along the tests' +x (Blender's +x too), tilted down by the pitch.
camera_object.rotation_euler = (math.pi / 2 - described["pitch"], 0, -math.pi / 2)
scene.collection.objects.link(camera_object)
scene.camera = camera_object

bpy.ops.mesh.primitive_plane_add(size=described["ground_size"], location=(0, 0, 0))
ground = bpy.context.active_object
material = bpy.data.materials.new("ground")
material.use_nodes = True
inputs = material.node_tree.nodes["Principled BSDF"].inputs
inputs["Base Color"].default_value = (*described["ground_colour"], 1)
inputs["Roughness"].default_value = described["ground_roughness"]
ground.data.materials.append(material)

for index, ball in enumerate(described["spheres"]):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=128, ring_count=64, radius=ball["radius"], location=blender_place(ball["place"]))
    sphere = bpy.context.active_object
    bpy.ops.object.shade_smooth()
    material = bpy.data.materials.new(f"material {index}")
    material.use_nodes = True
    inputs = material.node_tree.nodes["Principled BSDF"].inputs
    inputs["Base Color"].default_value = (*ball["colour"], 1)
    inputs["Metallic"].default_value = ball["metallic"]
    inputs["Roughness"].default_value = ball["roughness"]
    inputs["IOR"].default_value = 1.5
    sphere.data.materials.append(material)
    sphere.visible_shadow = False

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

# What the sun and the sky give a horizontal surface: a white plane with no gloss, seen from straight above, lit with and
# without the sun's disc; a Lambertian plane's radiance is its irradiance over pi.
for sphere in [item for item in bpy.data.objects if item.name.startswith("Sphere")]:
    bpy.data.objects.remove(sphere, do_unlink=True)
inputs = ground.data.materials[0].node_tree.nodes["Principled BSDF"].inputs
inputs["Base Color"].default_value = (1, 1, 1, 1)
inputs["Roughness"].default_value = 1
inputs["Specular IOR Level"].default_value = 0
camera.angle_y = math.radians(20)
camera_object.location = (0, 0, 5)
camera_object.rotation_euler = (0, 0, 0)
scene.render.resolution_x = 16
scene.render.resolution_y = 16
scene.cycles.samples = 512


def plane_irradiance(with_sun):
    sky.sun_disc = with_sun
    scene.render.filepath = arguments[1] + ".plane.exr"
    bpy.ops.render.render(write_still=True)
    plane = bpy.data.images.load(arguments[1] + ".plane.exr", check_existing=False)
    values = list(plane.pixels)
    count = len(values) // 4
    mean = [sum(values[at * 4 + channel] for at in range(count)) / count * math.pi for channel in range(3)]
    bpy.data.images.remove(plane)
    return mean


lit = plane_irradiance(True)
dark = plane_irradiance(False)
with open(arguments[1] + ".json", "w", encoding="utf-8") as file:
    json.dump({"sky": dark, "sun": [lit[channel] - dark[channel] for channel in range(3)]}, file)
