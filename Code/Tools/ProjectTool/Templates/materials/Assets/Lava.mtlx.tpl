<?xml version="1.0"?>
<materialx version="1.39" colorspace="lin_rec709">
  <nodegraph name="made">
    <input name="crust" type="color3" value="0.018, 0.014, 0.013" uiname="Crust"/>
    <input name="heat" type="float" value="1900" uiname="Heat" uisoftmin="1700" uisoftmax="4000" doc="How hot what glows between the pieces is, in kelvins."/>
    <input name="brightness" type="float" value="5200" uiname="Brightness" uisoftmin="0" uisoftmax="30000" doc="In cd/m²."/>
    <input name="speed" type="float" value="0.05" uiname="Speed" uisoftmin="0" uisoftmax="0.5"/>
    <position name="where" type="vector3"/>
    <time name="seconds" type="float">
      <input name="speed" type="float" interfacename="speed"/>
    </time>
    <combine3 name="onward" type="vector3">
      <input name="in2" type="float" nodename="seconds"/>
    </combine3>
    <subtract name="sinking" type="vector3">
      <input name="in1" type="vector3" nodename="where"/>
      <input name="in2" type="vector3" nodename="onward"/>
    </subtract>
    <multiply name="finer" type="vector3">
      <input name="in1" type="vector3" nodename="sinking"/>
      <input name="in2" type="float" value="6"/>
    </multiply>
    <fractal3d name="uneven" type="float">
      <input name="octaves" type="integer" value="5"/>
      <input name="position" type="vector3" nodename="finer"/>
    </fractal3d>
    <fluxion_code name="to_the_edge" type="float" fluxion_file="{{Asset:Assets/nodes/cracks.fxs}}" fluxion_function="cracks">
      <input name="scale" type="float" value="4.2"/>
      <input name="position" type="vector3" nodename="sinking"/>
    </fluxion_code>
    <multiply name="torn" type="float">
      <input name="in1" type="float" nodename="uneven"/>
      <input name="in2" type="float" value="0.07"/>
    </multiply>
    <add name="edge" type="float">
      <input name="in1" type="float" nodename="to_the_edge"/>
      <input name="in2" type="float" nodename="torn"/>
    </add>
    <smoothstep name="cooled" type="float" doc="Nought in a crack, one on the crust.">
      <input name="in" type="float" nodename="edge"/>
      <input name="low" type="float" value="0"/>
      <input name="high" type="float" value="0.13"/>
    </smoothstep>
    <invert name="glowing" type="float">
      <input name="in" type="float" nodename="cooled"/>
    </invert>
    <power name="glow" type="float">
      <input name="in1" type="float" nodename="glowing"/>
      <input name="in2" type="float" value="2"/>
    </power>
    <blackbody name="hot" type="color3">
      <input name="temperature" type="float" interfacename="heat"/>
    </blackbody>
    <multiply name="strong" type="float">
      <input name="in1" type="float" nodename="glow"/>
      <input name="in2" type="float" interfacename="brightness"/>
    </multiply>
    <multiply name="light" type="color3">
      <input name="in1" type="color3" nodename="hot"/>
      <input name="in2" type="float" nodename="strong"/>
    </multiply>
    <dot name="crust_colour" type="color3">
      <input name="in" type="color3" interfacename="crust"/>
    </dot>
    <multiply name="grains" type="float">
      <input name="in1" type="float" nodename="uneven"/>
      <input name="in2" type="float" value="0.3"/>
    </multiply>
    <add name="high" type="float">
      <input name="in1" type="float" nodename="cooled"/>
      <input name="in2" type="float" nodename="grains"/>
    </add>
    <bump name="relief" type="vector3">
      <input name="height" type="float" nodename="high"/>
      <input name="scale" type="float" value="0.03"/>
    </bump>
    <output name="crust" type="color3" nodename="crust_colour"/>
    <output name="light" type="color3" nodename="light"/>
    <output name="normal" type="vector3" nodename="relief"/>
  </nodegraph>
  <open_pbr_surface name="surface" type="surfaceshader">
    <input name="base_color" type="color3" nodegraph="made" output="crust"/>
    <input name="specular_roughness" type="float" value="0.7"/>
    <input name="emission_luminance" type="float" value="1"/>
    <input name="emission_color" type="color3" nodegraph="made" output="light"/>
    <input name="geometry_normal" type="vector3" nodegraph="made" output="normal"/>
  </open_pbr_surface>
  <surfacematerial name="Lava" type="material">
    <input name="surfaceshader" type="surfaceshader" nodename="surface"/>
  </surfacematerial>
</materialx>
