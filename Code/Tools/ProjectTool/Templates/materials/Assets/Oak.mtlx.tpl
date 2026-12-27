<?xml version="1.0"?>
<materialx version="1.39" colorspace="lin_rec709">
  <nodegraph name="made">
    <input name="light_wood" type="color3" value="0.44, 0.255, 0.125" uiname="Light wood"/>
    <input name="dark_wood" type="color3" value="0.2, 0.095, 0.04" uiname="Dark wood"/>
    <input name="rings" type="float" value="1.4" uiname="Rings" uisoftmin="0.3" uisoftmax="5"/>
    <input name="heart" type="vector3" value="0.1, -0.45, 0.35" uiname="The heart of the trunk" doc="Where the middle of the rings is."/>
    <position name="where" type="vector3"/>
    <subtract name="from_heart" type="vector3">
      <input name="in1" type="vector3" nodename="where"/>
      <input name="in2" type="vector3" interfacename="heart"/>
    </subtract>
    <multiply name="coarse" type="vector3">
      <input name="in1" type="vector3" nodename="from_heart"/>
      <input name="in2" type="vector3" value="2.2, 0.5, 2.2"/>
    </multiply>
    <fractal3d name="uneven" type="float" doc="No trunk is quite round.">
      <input name="octaves" type="integer" value="3"/>
      <input name="position" type="vector3" nodename="coarse"/>
    </fractal3d>
    <fluxion_code name="years" type="float" fluxion_file="{{Asset:Assets/nodes/wave.fxs}}" fluxion_function="wave">
      <input name="kind" type="string" value="rings"/>
      <input name="profile" type="string" value="saw"/>
      <input name="way" type="vector3" value="0.12, 1, 0.08"/>
      <input name="scale" type="float" interfacename="rings"/>
      <input name="distortion" type="float" value="3.2"/>
      <input name="pushed_by" type="float" nodename="uneven"/>
      <input name="position" type="vector3" nodename="from_heart"/>
    </fluxion_code>
    <multiply name="long" type="vector3">
      <input name="in1" type="vector3" nodename="from_heart"/>
      <input name="in2" type="vector3" value="95, 5, 95"/>
    </multiply>
    <fractal3d name="fibres" type="float" doc="Fine lines along the trunk.">
      <input name="octaves" type="integer" value="3"/>
      <input name="position" type="vector3" nodename="long"/>
    </fractal3d>
    <remap name="fibre" type="float">
      <input name="in" type="float" nodename="fibres"/>
      <input name="inlow" type="float" value="-0.6"/>
      <input name="inhigh" type="float" value="0.6"/>
      <input name="outlow" type="float" value="0.62"/>
      <input name="outhigh" type="float" value="1.15"/>
    </remap>
    <mix name="ringed" type="color3">
      <input name="bg" type="color3" interfacename="light_wood"/>
      <input name="fg" type="color3" interfacename="dark_wood"/>
      <input name="mix" type="float" nodename="years"/>
    </mix>
    <multiply name="grained" type="color3">
      <input name="in1" type="color3" nodename="ringed"/>
      <input name="in2" type="float" nodename="fibre"/>
    </multiply>
    <remap name="rough" type="float">
      <input name="in" type="float" nodename="years"/>
      <input name="inlow" type="float" value="0"/>
      <input name="inhigh" type="float" value="1"/>
      <input name="outlow" type="float" value="0.42"/>
      <input name="outhigh" type="float" value="0.58"/>
    </remap>
    <bump name="relief" type="vector3">
      <input name="height" type="float" nodename="fibres"/>
      <input name="scale" type="float" value="0.0006"/>
    </bump>
    <output name="colour" type="color3" nodename="grained"/>
    <output name="roughness" type="float" nodename="rough"/>
    <output name="normal" type="vector3" nodename="relief"/>
  </nodegraph>
  <open_pbr_surface name="surface" type="surfaceshader">
    <input name="base_color" type="color3" nodegraph="made" output="colour"/>
    <input name="specular_roughness" type="float" nodegraph="made" output="roughness"/>
    <input name="geometry_normal" type="vector3" nodegraph="made" output="normal"/>
  </open_pbr_surface>
  <surfacematerial name="Oak" type="material">
    <input name="surfaceshader" type="surfaceshader" nodename="surface"/>
  </surfacematerial>
</materialx>
