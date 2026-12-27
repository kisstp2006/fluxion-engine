<?xml version="1.0"?>
<materialx version="1.39" colorspace="lin_rec709">
  <nodegraph name="made">
    <input name="mud" type="color3" value="0.33, 0.2, 0.115" uiname="Mud"/>
    <input name="crack" type="color3" value="0.055, 0.03, 0.018" uiname="In the cracks"/>
    <input name="pieces" type="float" value="5.5" uiname="Pieces in a metre" uisoftmin="1" uisoftmax="20"/>
    <position name="where" type="vector3"/>
    <multiply name="finer" type="vector3">
      <input name="in1" type="vector3" nodename="where"/>
      <input name="in2" type="float" value="9"/>
    </multiply>
    <fractal3d name="uneven" type="float">
      <input name="octaves" type="integer" value="5"/>
      <input name="position" type="vector3" nodename="finer"/>
    </fractal3d>
    <fluxion_code name="to_the_edge" type="float" fluxion_file="{{Asset:Assets/nodes/cracks.fxs}}" fluxion_function="cracks">
      <input name="scale" type="float" interfacename="pieces"/>
      <input name="position" type="vector3" nodename="where"/>
    </fluxion_code>
    <multiply name="torn" type="float" doc="The edges of the pieces are not straight.">
      <input name="in1" type="float" nodename="uneven"/>
      <input name="in2" type="float" value="0.035"/>
    </multiply>
    <add name="edge" type="float">
      <input name="in1" type="float" nodename="to_the_edge"/>
      <input name="in2" type="float" nodename="torn"/>
    </add>
    <smoothstep name="piece" type="float" doc="One on a piece, nought in a crack.">
      <input name="in" type="float" nodename="edge"/>
      <input name="low" type="float" value="0.012"/>
      <input name="high" type="float" value="0.075"/>
    </smoothstep>
    <remap name="shade" type="float">
      <input name="in" type="float" nodename="uneven"/>
      <input name="inlow" type="float" value="-0.7"/>
      <input name="inhigh" type="float" value="0.7"/>
      <input name="outlow" type="float" value="0.75"/>
      <input name="outhigh" type="float" value="1.2"/>
    </remap>
    <multiply name="dusty" type="color3">
      <input name="in1" type="color3" interfacename="mud"/>
      <input name="in2" type="float" nodename="shade"/>
    </multiply>
    <mix name="both" type="color3">
      <input name="bg" type="color3" interfacename="crack"/>
      <input name="fg" type="color3" nodename="dusty"/>
      <input name="mix" type="float" nodename="piece"/>
    </mix>
    <multiply name="grains" type="float">
      <input name="in1" type="float" nodename="uneven"/>
      <input name="in2" type="float" value="0.12"/>
    </multiply>
    <add name="high" type="float">
      <input name="in1" type="float" nodename="piece"/>
      <input name="in2" type="float" nodename="grains"/>
    </add>
    <bump name="relief" type="vector3">
      <input name="height" type="float" nodename="high"/>
      <input name="scale" type="float" value="0.012"/>
    </bump>
    <output name="colour" type="color3" nodename="both"/>
    <output name="normal" type="vector3" nodename="relief"/>
  </nodegraph>
  <open_pbr_surface name="surface" type="surfaceshader">
    <input name="base_color" type="color3" nodegraph="made" output="colour"/>
    <input name="specular_roughness" type="float" value="0.92"/>
    <input name="geometry_normal" type="vector3" nodegraph="made" output="normal"/>
  </open_pbr_surface>
  <surfacematerial name="Mud" type="material">
    <input name="surfaceshader" type="surfaceshader" nodename="surface"/>
  </surfacematerial>
</materialx>
