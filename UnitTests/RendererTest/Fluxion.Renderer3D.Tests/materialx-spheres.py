# SPDX-License-Identifier: MIT OR Apache-2.0
# Renders open_pbr_surface material spheres with MaterialX's own GLSL generator and renderer, as the references the 3D
# renderer's materials are compared with, with the Python Blender ships, which has MaterialX and its renderer:
# C:\Tools\blender\5.3\python\bin\python.exe materialx-spheres.py scene.json picture.bin
# The scene is in the tests' space (y up); each material is a sphere at the origin seen from the camera, lit only by
# one directional light: no environment, no shadows, no occlusion, no tone mapping. The pictures are linear light,
# four floats a pixel, the top row first, one after another; the background is zero.
import ctypes
import json
import math
import os
import sys

import numpy
import MaterialX as mx
from MaterialX import PyMaterialXGenGlsl as mx_glsl
from MaterialX import PyMaterialXGenShader as mx_gen
from MaterialX import PyMaterialXRender as mx_render
from MaterialX import PyMaterialXRenderGlsl as mx_render_glsl

SEGMENTS, RINGS = 256, 128
SURFACE = "sphere_surface"

arguments = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
with open(arguments[0], encoding="utf-8") as file:
    described = json.load(file)
width, height, radius = described["width"], described["height"], described["radius"]


def write_sphere(path):
    """A UV sphere of the scene's radius as an OBJ: exact normals, u around from +x toward -z, v up."""
    lines = []
    for ring in range(RINGS + 1):
        theta = math.pi * ring / RINGS
        for segment in range(SEGMENTS + 1):
            phi = 2 * math.pi * segment / SEGMENTS
            normal = (math.sin(theta) * math.cos(phi), math.cos(theta), -math.sin(theta) * math.sin(phi))
            lines.append("v %.9g %.9g %.9g" % tuple(radius * n for n in normal))
            lines.append("vn %.9g %.9g %.9g" % normal)
            lines.append("vt %.9g %.9g" % (segment / SEGMENTS, 1 - ring / RINGS))
    for ring in range(RINGS):
        for segment in range(SEGMENTS):
            a = ring * (SEGMENTS + 1) + segment + 1
            b, c, d = a + SEGMENTS + 1, a + SEGMENTS + 2, a + 1
            if ring != RINGS - 1:
                lines.append(f"f {a}/{a}/{a} {b}/{b}/{b} {c}/{c}/{c}")
            if ring != 0:
                lines.append(f"f {a}/{a}/{a} {c}/{c}/{c} {d}/{d}/{d}")
    with open(path, "w", encoding="ascii") as file:
        file.write("\n".join(lines) + "\n")


def value_string(kind, value):
    """A JSON value as MaterialX writes a value of type `kind`."""
    if kind == "boolean":
        return "true" if value else "false"
    if kind == "integer":
        return str(int(value))
    if kind == "float":
        return repr(float(value))
    size = {"color3": 3, "color4": 4, "vector2": 2, "vector3": 3, "vector4": 4}[kind]
    if len(value) != size:
        raise ValueError(f"a {kind} has {size} numbers, not {value}")
    return ", ".join(repr(float(number)) for number in value)


def floats(image):
    """A captured picture's floats, the top row first (OpenGL reads the bottom row first)."""
    capsule = image.getResourceBuffer()
    ctypes.pythonapi.PyCapsule_GetName.restype = ctypes.c_char_p
    ctypes.pythonapi.PyCapsule_GetName.argtypes = [ctypes.py_object]
    ctypes.pythonapi.PyCapsule_GetPointer.restype = ctypes.c_void_p
    ctypes.pythonapi.PyCapsule_GetPointer.argtypes = [ctypes.py_object, ctypes.c_char_p]
    pointer = ctypes.pythonapi.PyCapsule_GetPointer(capsule, ctypes.pythonapi.PyCapsule_GetName(capsule))
    shape = (image.getHeight(), image.getWidth(), image.getChannelCount())
    data = numpy.frombuffer(ctypes.string_at(pointer, shape[0] * shape[1] * shape[2] * 4), dtype=numpy.float32)
    return data.reshape(shape)[::-1].copy()


search_path = mx.getDefaultDataSearchPath()
libraries = mx.createDocument()
mx.loadLibraries(mx.getDefaultDataLibraryFolders(), search_path, libraries)

generator = mx_glsl.GlslShaderGenerator.create()
context = mx_gen.GenContext(generator)
context.registerSourceCodeSearchPath(search_path)
options = context.getOptions()
options.hwSpecularEnvironmentMethod = mx_gen.HwSpecularEnvironmentMethod.SPECULAR_ENVIRONMENT_NONE
options.hwMaxActiveLightSources = 1
options.hwShadowMap = False
options.hwAmbientOcclusion = False
options.hwTransparency = False
options.hwSrgbEncodeOutput = False

lights = mx.createDocument()
lights.importLibrary(libraries)
sun = lights.addNode("directional_light", "sun", "lightshader")
sun.setInputValue("direction", mx.Vector3(*map(float, described["light"]["direction"])))
sun.setInputValue("color", mx.Color3(*map(float, described["light"]["colour"])))
sun.setInputValue("intensity", float(described["light"]["intensity"]))
light_handler = mx_render.LightHandler.create()
light_handler.registerLights(lights, [sun], context)
light_handler.setLightSources([sun])
light_handler.setDirectLighting(True)
light_handler.setIndirectLighting(False)

renderer = mx_render_glsl.GlslRenderer.create(width, height, mx_render.BaseType.FLOAT)
renderer.initialize()
renderer.setLightHandler(light_handler)
renderer.setImageHandler(mx_render_glsl.GLTextureHandler.create(mx_render.StbImageLoader.create()))
sphere = arguments[1] + ".sphere.obj"
write_sphere(sphere)
try:
    if not renderer.getGeometryHandler().loadGeometry(mx.FilePath(sphere), False):
        raise RuntimeError(f"MaterialX could not load {sphere}")
finally:
    os.remove(sphere)

# MaterialX's camera: row vectors, the view right-handed and looking along -z, as the tests' camera is.
camera = renderer.getCamera()
eye = mx.Vector3(*map(float, described["camera"]))
distance = eye.getMagnitude()
near, far = max((distance - radius) * 0.5, 1e-3), (distance + radius) * 2
top = math.tan(described["field_of_view"] / 2) * near
camera.setWorldMatrix(mx.Matrix44.IDENTITY)
camera.setViewMatrix(mx_render.Camera.createViewMatrix(eye, mx.Vector3(0, 0, 0), mx.Vector3(0, 1, 0)))
camera.setProjectionMatrix(mx_render.Camera.createPerspectiveMatrix(-top * width / height, top * width / height, -top, top, near, far))
camera.setViewportSize(mx.Vector2(width, height))


def build(element):
    """MaterialX's shader for `element`, as the renderer's program."""
    shader = generator.generate("spheres", element, context)
    program = renderer.getProgram()
    program.setStages(shader)
    # MaterialX 1.39.4 declares u_refractionTwoSided only with an environment, but its refraction code, which with no
    # environment refracts nothing, reads it all the same: declared here as the generator would.
    pixel = shader.getSourceCode(mx_gen.PIXEL_STAGE)
    if "u_refractionTwoSided" in pixel and "uniform bool u_refractionTwoSided" not in pixel:
        program.addStage(mx_gen.PIXEL_STAGE, pixel.replace("\n", "\nuniform bool u_refractionTwoSided = false;\n", 1))
    program.build()
    renderer.validateInputs()
    if os.environ.get("MATERIALX_SPHERES_SOURCE"):
        for stage in (mx_gen.VERTEX_STAGE, mx_gen.PIXEL_STAGE):
            with open(f"{os.environ['MATERIALX_SPHERES_SOURCE']}-{element.getName()}-{stage}.glsl", "w", encoding="utf-8") as source:
                source.write(program.getStageSourceCode(stage))
    return shader, program


def draw():
    renderer.render()
    return floats(renderer.captureImage(None))


# The renderer clears to a grey of its own: the sphere is where a constant one is drawn.
mask = mx.createDocument()
mask.importLibrary(libraries)
one = mask.addNode("constant", "one", "color3")
one.setInputValue("value", mx.Color3(1, 1, 1))
covered = mask.addOutput("covered", "color3")
covered.setConnectedNode(one)
build(covered)
coverage = draw()[:, :, 0] > 0.5

# One shader for every material, its inputs uniforms: what MaterialX generates for open_pbr_surface is the same code
# whatever the inputs' values are, only the uniforms' initial values differ.
definition = libraries.getNodeDef("ND_open_pbr_surface_surfaceshader")
document = mx.createDocument()
document.importLibrary(libraries)
surface = document.addNode("open_pbr_surface", SURFACE, "surfaceshader")
shader, program = build(document.addMaterialNode("sphere_material", surface))
uniforms = shader.getStage(mx_gen.PIXEL_STAGE).getUniformBlock(mx_gen.HW_PUBLIC_UNIFORMS)
variables = {uniforms[i].getPath(): uniforms[i].getVariable() for i in range(uniforms.size())}
settable = [declared for declared in definition.getActiveInputs() if f"{SURFACE}/{declared.getName()}" in variables]

with open(arguments[1], "wb") as file:
    for material in described["materials"]:
        given = dict(material.get("inputs", {}))
        program.bind()
        for declared in settable:
            name, kind = declared.getName(), declared.getType()
            text = value_string(kind, given.pop(name)) if name in given else declared.getValueString()
            value = mx.Value.createValueFromStrings(text, kind)
            if value is None:
                raise ValueError(f"{material['name']}: {name} cannot be {text}")
            program.bindUniform(variables[f"{SURFACE}/{name}"], value, False)
        if given:
            raise KeyError(f"{material['name']}: open_pbr_surface has no input {', '.join(given)} that takes a value")
        picture = draw()
        picture[~coverage] = 0
        file.write(picture.astype("<f4").tobytes())
        luminance = picture[:, :, :3] @ numpy.array([0.2126, 0.7152, 0.0722], dtype=numpy.float32)
        brightest = picture[numpy.unravel_index(numpy.argmax(luminance), luminance.shape)][:3]
        middle = picture[(height - 1) // 2:height // 2 + 1, (width - 1) // 2:width // 2 + 1, :3].mean(axis=(0, 1))
        print(f"{material['name']}: brightest {', '.join(f'{v:.6g}' for v in brightest)}; middle {', '.join(f'{v:.6g}' for v in middle)}")
