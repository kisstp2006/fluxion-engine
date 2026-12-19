# SPDX-License-Identifier: MIT OR Apache-2.0
# Renders the OpenPBR spheres the 3D renderer's tests describe in Blender Cycles, each material as its Principled BSDF
# has OpenPBR's inputs, as the second reference they are compared with. The base under a coat is given OpenPBR's
# roughness and IOR there; Cycles' coat does not darken what is under it, and the tests draw their coated spheres
# without OpenPBR's darkening against these:
# blender --background --factory-startup --python openpbr-cycles.py -- scene.json picture.bin
# The scene is the one materialx-spheres.py reads, in the tests' space (y up, the camera looking along -z), one sphere
# at the middle lit by one sun; the pictures are linear light, four floats a pixel, the top row first, one sphere's
# after another. Only light straight from the sun is drawn, as the renderer's spheres are.
import json
import math
import os
import struct
import sys

import bpy
from mathutils import Vector

arguments = sys.argv[sys.argv.index("--") + 1:]
with open(arguments[0], encoding="utf-8") as file:
    described = json.load(file)

SAMPLES = 256
# open_pbr_surface's defaults, where a sphere does not say.
DEFAULTS = {
    "base_weight": 1.0, "base_color": [0.8, 0.8, 0.8], "base_diffuse_roughness": 0.0, "base_metalness": 0.0,
    "specular_weight": 1.0, "specular_color": [1.0, 1.0, 1.0], "specular_roughness": 0.3, "specular_ior": 1.5,
    "specular_roughness_anisotropy": 0.0,
    "subsurface_weight": 0.0, "subsurface_color": [0.8, 0.8, 0.8], "subsurface_radius": 1.0, "subsurface_radius_scale": [1.0, 0.5, 0.25],
    "coat_weight": 0.0, "coat_color": [1.0, 1.0, 1.0], "coat_roughness": 0.0, "coat_ior": 1.6,
    "fuzz_weight": 0.0, "fuzz_color": [1.0, 1.0, 1.0], "fuzz_roughness": 0.5,
    "thin_film_weight": 0.0, "thin_film_thickness": 0.5, "thin_film_ior": 1.4,
    "emission_luminance": 0.0, "emission_color": [1.0, 1.0, 1.0],
}
NANOMETRES_PER_MICROMETRE = 1000.0
# Cycles stretches by sqrt(1 - 0.9 anisotropic), so its anisotropic is OpenPBR's over 0.9.
CYCLES_ANISOTROPY_SPAN = 0.9


def blender_place(place):
    """The tests' (x, y, z), y up, in Blender's z-up space."""
    return Vector((place[0], -place[2], place[1]))


def colour(value):
    return list(value) if isinstance(value, list) else [value, value, value]


def set_input(inputs, name, value):
    """An input the Principled BSDF of this Blender has; the older ones lack a few."""
    if name in inputs:
        inputs[name].default_value = value


def cycles_roughness(roughness, anisotropy):
    """Cycles' roughness and anisotropy for OpenPBR's. OpenPBR's alpha is r * r * sqrt(2 / (1 + (1 - a)^2)) along the
    tangent and 1 - a of that across it; Cycles divides and multiplies r * r by sqrt(1 - 0.9 a)."""
    if anisotropy <= 0:
        return roughness, 0.0
    along = roughness * roughness * math.sqrt(2 / (1 + (1 - anisotropy) ** 2))
    across = (1 - anisotropy) * along
    return math.sqrt(math.sqrt(along * across)), min(anisotropy / CYCLES_ANISOTROPY_SPAN, 1.0)


def under_coat(values):
    """The base's roughness and IOR as OpenPBR has them under its coat, which Blender's Principled does not: rougher
    by the coat's roughness, the IOR the base's over the coat's (or the coat's over the base's, past total internal
    reflection), each by the coat's weight."""
    coat, roughness, ior = values["coat_weight"], values["specular_roughness"], values["specular_ior"]
    coated_roughness = min(1.0, roughness ** 4 + 2 * values["coat_roughness"] ** 4) ** 0.25
    ratio = ior / values["coat_ior"]
    coated_ior = ratio if ratio > 1 else 1 / ratio
    return roughness + coat * (coated_roughness - roughness), ior + coat * (coated_ior - ior)


def principled(node, values, metallic):
    """A Principled BSDF of OpenPBR's inputs, all dielectric or all metal: Blender's layers as OpenPBR's do, its
    specular level a scale on F0 at one half, its subsurface coloured by the base."""
    inputs = node.inputs
    weight = values["subsurface_weight"]
    base = [b * values["base_weight"] for b in colour(values["base_color"])]
    under = colour(values["subsurface_color"])
    coated_roughness, coated_ior = under_coat(values)
    roughness, anisotropy = cycles_roughness(coated_roughness, values["specular_roughness_anisotropy"])
    set_input(inputs, "Base Color", (*[b * (1 - weight) + s * weight for b, s in zip(base, under)], 1))
    set_input(inputs, "Diffuse Roughness", values["base_diffuse_roughness"])
    set_input(inputs, "Metallic", metallic)
    set_input(inputs, "Specular IOR Level", 0.5 * values["specular_weight"])
    set_input(inputs, "Specular Tint", (*colour(values["specular_color"]), 1))
    set_input(inputs, "Roughness", roughness)
    set_input(inputs, "IOR", coated_ior)
    set_input(inputs, "Anisotropic", anisotropy)
    set_input(inputs, "Subsurface Weight", weight)
    set_input(inputs, "Subsurface Radius", colour(values["subsurface_radius_scale"]))
    set_input(inputs, "Subsurface Scale", values["subsurface_radius"])
    set_input(inputs, "Coat Weight", values["coat_weight"])
    set_input(inputs, "Coat Tint", (*colour(values["coat_color"]), 1))
    set_input(inputs, "Coat Roughness", values["coat_roughness"])
    set_input(inputs, "Coat IOR", values["coat_ior"])
    set_input(inputs, "Sheen Weight", values["fuzz_weight"])
    set_input(inputs, "Sheen Tint", (*colour(values["fuzz_color"]), 1))
    set_input(inputs, "Sheen Roughness", values["fuzz_roughness"])
    film = values["thin_film_thickness"] * NANOMETRES_PER_MICROMETRE if values["thin_film_weight"] > 0 else 0.0
    set_input(inputs, "Thin Film Thickness", film)
    set_input(inputs, "Thin Film IOR", values["thin_film_ior"])
    set_input(inputs, "Emission Color", (*colour(values["emission_color"]), 1))
    set_input(inputs, "Emission Strength", values["emission_luminance"])
    node.subsurface_method = "RANDOM_WALK"


def surface(material, values):
    """OpenPBR's surface: the dielectric and the metal mixed by metalness, as Blender's metallic mixes them, but the
    metal's lobe weighted by specular_weight as OpenPBR's is, which Blender's specular level leaves alone. The weight
    goes through a mix with a black emission. Both lobes carry the coat, the fuzz and the emission."""
    nodes, links = material.node_tree.nodes, material.node_tree.links
    dielectric = nodes["Principled BSDF"]
    principled(dielectric, values, 0.0)
    metalness = values["base_metalness"]
    if metalness <= 0:
        return
    metal = nodes.new("ShaderNodeBsdfPrincipled")
    principled(metal, values, 1.0)
    black = nodes.new("ShaderNodeEmission")
    black.inputs["Strength"].default_value = 0
    weighted = nodes.new("ShaderNodeMixShader")
    weighted.inputs["Fac"].default_value = 1 - values["specular_weight"]
    links.new(metal.outputs["BSDF"], weighted.inputs[1])
    links.new(black.outputs["Emission"], weighted.inputs[2])
    mixed = nodes.new("ShaderNodeMixShader")
    mixed.inputs["Fac"].default_value = metalness
    links.new(dielectric.outputs["BSDF"], mixed.inputs[1])
    links.new(weighted.outputs["Shader"], mixed.inputs[2])
    links.new(mixed.outputs["Shader"], nodes["Material Output"].inputs["Surface"])


bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.render.engine = "CYCLES"
scene.cycles.device = "CPU"
scene.cycles.samples = SAMPLES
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

sun = bpy.data.lights.new("sun", type="SUN")
sun.energy = described["light"]["intensity"]
sun.color = described["light"]["colour"]
sun.angle = 0.0
sun_object = bpy.data.objects.new("sun", sun)
sun_object.rotation_euler = blender_place(described["light"]["direction"]).to_track_quat("-Z", "Y").to_euler()
scene.collection.objects.link(sun_object)

bpy.ops.mesh.primitive_uv_sphere_add(segments=192, ring_count=96, radius=described["radius"], location=(0, 0, 0))
sphere = bpy.context.active_object
bpy.ops.object.shade_smooth()

scene.render.image_settings.file_format = "OPEN_EXR"
scene.render.image_settings.color_depth = "32"
with open(arguments[1] + ".part", "wb") as output:
    for index, entry in enumerate(described["materials"]):
        values = dict(DEFAULTS)
        values.update(entry["inputs"])
        material = bpy.data.materials.new(f"material {index}")
        material.use_nodes = True
        surface(material, values)
        sphere.data.materials.clear()
        sphere.data.materials.append(material)
        scene.render.filepath = arguments[1] + f".{index}.exr"
        bpy.ops.render.render(write_still=True)
        picture = bpy.data.images.load(scene.render.filepath)
        width, height = picture.size
        pixels = list(picture.pixels)
        for row in range(height - 1, -1, -1):
            start = row * width * 4
            output.write(struct.pack(f"<{width * 4}f", *pixels[start:start + width * 4]))
        bpy.data.images.remove(picture)
        os.remove(scene.render.filepath)
os.replace(arguments[1] + ".part", arguments[1])
