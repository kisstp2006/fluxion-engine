<?xml version="1.0"?>
<materialx version="1.39" colorspace="lin_rec709">
  <nodegraph name="made">
    <input name="one" type="color3" value="0.4, 0.105, 0.06" uiname="Bricks"/>
    <input name="other" type="color3" value="0.22, 0.062, 0.045" uiname="Darker bricks"/>
    <input name="joint" type="color3" value="0.42, 0.4, 0.36" uiname="Mortar"/>
    <input name="width" type="float" value="0.25" uiname="Width" uisoftmin="0.05" uisoftmax="1" doc="Of one brick, in metres."/>
    <input name="height" type="float" value="0.0833333" uiname="Height" uisoftmin="0.02" uisoftmax="0.5"/>
    <fluxion_code name="which" type="float" fluxion_file="{{Asset:Assets/nodes/brick.fxs}}" fluxion_function="brick_tint">
      <input name="width" type="float" interfacename="width"/>
      <input name="height" type="float" interfacename="height"/>
    </fluxion_code>
    <fluxion_code name="mortar" type="float" fluxion_file="{{Asset:Assets/nodes/brick.fxs}}" fluxion_function="brick_mortar">
      <input name="width" type="float" interfacename="width"/>
      <input name="height" type="float" interfacename="height"/>
      <input name="mortar" type="float" value="0.011"/>
      <input name="smoothness" type="float" value="0.7"/>
    </fluxion_code>
    <position name="where" type="vector3"/>
    <multiply name="fine" type="vector3">
      <input name="in1" type="vector3" nodename="where"/>
      <input name="in2" type="float" value="34"/>
    </multiply>
    <fractal3d name="crumbs" type="float">
      <input name="octaves" type="integer" value="4"/>
      <input name="position" type="vector3" nodename="fine"/>
    </fractal3d>
    <mix name="brick" type="color3">
      <input name="bg" type="color3" interfacename="one"/>
      <input name="fg" type="color3" interfacename="other"/>
      <input name="mix" type="float" nodename="which"/>
    </mix>
    <remap name="worn" type="float">
      <input name="in" type="float" nodename="crumbs"/>
      <input name="inlow" type="float" value="-0.7"/>
      <input name="inhigh" type="float" value="0.7"/>
      <input name="outlow" type="float" value="0.7"/>
      <input name="outhigh" type="float" value="1.25"/>
    </remap>
    <multiply name="uneven_brick" type="color3">
      <input name="in1" type="color3" nodename="brick"/>
      <input name="in2" type="float" nodename="worn"/>
    </multiply>
    <mix name="wall" type="color3">
      <input name="bg" type="color3" nodename="uneven_brick"/>
      <input name="fg" type="color3" interfacename="joint"/>
      <input name="mix" type="float" nodename="mortar"/>
    </mix>
    <multiply name="crumbled" type="float">
      <input name="in1" type="float" nodename="crumbs"/>
      <input name="in2" type="float" value="0.12"/>
    </multiply>
    <subtract name="high" type="float" doc="The mortar lies deeper than the bricks.">
      <input name="in1" type="float" nodename="crumbled"/>
      <input name="in2" type="float" nodename="mortar"/>
    </subtract>
    <bump name="relief" type="vector3">
      <input name="height" type="float" nodename="high"/>
      <input name="scale" type="float" value="0.007"/>
    </bump>
    <output name="colour" type="color3" nodename="wall"/>
    <output name="normal" type="vector3" nodename="relief"/>
  </nodegraph>
  <open_pbr_surface name="surface" type="surfaceshader">
    <input name="base_color" type="color3" nodegraph="made" output="colour"/>
    <input name="specular_roughness" type="float" value="0.85"/>
    <input name="geometry_normal" type="vector3" nodegraph="made" output="normal"/>
  </open_pbr_surface>
  <surfacematerial name="Bricks" type="material">
    <input name="surfaceshader" type="surfaceshader" nodename="surface"/>
  </surfacematerial>
</materialx>
