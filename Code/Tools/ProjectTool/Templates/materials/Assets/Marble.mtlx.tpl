<?xml version="1.0"?>
<materialx version="1.39" colorspace="lin_rec709">
  <nodegraph name="made">
    <input name="stone" type="color3" value="0.82, 0.8, 0.77" uiname="Stone"/>
    <input name="veins" type="color3" value="0.11, 0.12, 0.15" uiname="Veins"/>
    <input name="veins_a_metre" type="float" value="0.32" uiname="Veins in a metre" uisoftmin="0.1" uisoftmax="2"/>
    <input name="pushed" type="float" value="9" uiname="How torn they are" uisoftmin="0" uisoftmax="20"/>
    <position name="where" type="vector3"/>
    <multiply name="finer" type="vector3">
      <input name="in1" type="vector3" nodename="where"/>
      <input name="in2" type="float" value="2.2"/>
    </multiply>
    <fractal3d name="clouds" type="float" doc="What tears the straight stripes into veins.">
      <input name="octaves" type="integer" value="7"/>
      <input name="position" type="vector3" nodename="finer"/>
    </fractal3d>
    <fluxion_code name="stripes" type="float" fluxion_file="{{Asset:Assets/nodes/wave.fxs}}" fluxion_function="wave">
      <input name="way" type="vector3" value="1, 0.6, 0.3"/>
      <input name="scale" type="float" interfacename="veins_a_metre"/>
      <input name="distortion" type="float" interfacename="pushed"/>
      <input name="pushed_by" type="float" nodename="clouds"/>
      <input name="position" type="vector3" nodename="where"/>
    </fluxion_code>
    <power name="sharp" type="float" doc="Only the crests of the waves are veins.">
      <input name="in1" type="float" nodename="stripes"/>
      <input name="in2" type="float" value="9"/>
    </power>
    <multiply name="softer" type="float">
      <input name="in1" type="float" nodename="sharp"/>
      <input name="in2" type="float" value="0.85"/>
    </multiply>
    <mix name="both" type="color3">
      <input name="bg" type="color3" interfacename="stone"/>
      <input name="fg" type="color3" interfacename="veins"/>
      <input name="mix" type="float" nodename="softer"/>
    </mix>
    <output name="colour" type="color3" nodename="both"/>
  </nodegraph>
  <open_pbr_surface name="surface" type="surfaceshader">
    <input name="base_color" type="color3" nodegraph="made" output="colour"/>
    <input name="specular_roughness" type="float" value="0.12"/>
    <input name="coat_weight" type="float" value="0.5"/>
    <input name="coat_roughness" type="float" value="0.03"/>
  </open_pbr_surface>
  <surfacematerial name="Marble" type="material">
    <input name="surfaceshader" type="surfaceshader" nodename="surface"/>
  </surfacematerial>
</materialx>
