<?xml version="1.0"?>
<materialx version="1.39" colorspace="lin_rec709">
  <nodegraph name="made">
    <input name="deep" type="color3" value="0.008, 0.03, 0.12" uiname="Deep"/>
    <input name="middle" type="color3" value="0.01, 0.23, 0.25" uiname="Middle"/>
    <input name="bright" type="color3" value="0.75, 0.42, 0.08" uiname="Bright"/>
    <input name="depth" type="integer" value="3" uiname="Folded" uimin="0" uimax="10" doc="How often the colours run into each other."/>
    <input name="distortion" type="float" value="1.4" uiname="Distortion" uisoftmin="0" uisoftmax="5"/>
    <input name="scale" type="float" value="0.95" uiname="Scale" uisoftmin="0.1" uisoftmax="3"/>
    <fluxion_code name="folds" type="color3" fluxion_file="{{Asset:Assets/nodes/magic.fxs}}" fluxion_function="magic">
      <input name="depth" type="integer" interfacename="depth"/>
      <input name="distortion" type="float" interfacename="distortion"/>
      <input name="scale" type="float" interfacename="scale"/>
    </fluxion_code>
    <extract name="one" type="float">
      <input name="in" type="color3" nodename="folds"/>
      <input name="index" type="integer" value="0"/>
    </extract>
    <extract name="other" type="float">
      <input name="in" type="color3" nodename="folds"/>
      <input name="index" type="integer" value="1"/>
    </extract>
    <smoothstep name="ground" type="float">
      <input name="in" type="float" nodename="one"/>
      <input name="low" type="float" value="0.1"/>
      <input name="high" type="float" value="0.9"/>
    </smoothstep>
    <power name="thread" type="float" doc="Only where it is brightest: thin veins of gold.">
      <input name="in1" type="float" nodename="other"/>
      <input name="in2" type="float" value="7"/>
    </power>
    <mix name="two" type="color3">
      <input name="bg" type="color3" interfacename="deep"/>
      <input name="fg" type="color3" interfacename="middle"/>
      <input name="mix" type="float" nodename="ground"/>
    </mix>
    <mix name="three" type="color3">
      <input name="bg" type="color3" nodename="two"/>
      <input name="fg" type="color3" interfacename="bright"/>
      <input name="mix" type="float" nodename="thread"/>
    </mix>
    <output name="colour" type="color3" nodename="three"/>
    <output name="metal" type="float" nodename="thread"/>
  </nodegraph>
  <open_pbr_surface name="surface" type="surfaceshader">
    <input name="base_color" type="color3" nodegraph="made" output="colour"/>
    <input name="base_metalness" type="float" nodegraph="made" output="metal"/>
    <input name="specular_roughness" type="float" value="0.3"/>
    <input name="coat_weight" type="float" value="1"/>
    <input name="coat_roughness" type="float" value="0.02"/>
  </open_pbr_surface>
  <surfacematerial name="Enamel" type="material">
    <input name="surfaceshader" type="surfaceshader" nodename="surface"/>
  </surfacematerial>
</materialx>
