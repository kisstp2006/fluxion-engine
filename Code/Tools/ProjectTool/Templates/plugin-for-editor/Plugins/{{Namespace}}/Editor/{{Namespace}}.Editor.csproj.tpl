<Project>
  <!-- The half of the plugin that runs in the Fluxion editor. It is made with the editor's libraries and not with the game's, so the game's Directory.Build files do not
       count here. The editor builds it, again after each change, and says where it is; a build by hand looks for the installed one. -->
  <PropertyGroup>
    <ImportDirectoryBuildProps>false</ImportDirectoryBuildProps>
    <ImportDirectoryBuildTargets>false</ImportDirectoryBuildTargets>
    <FluxionEditor Condition="'$(FluxionEditor)' == ''">$(LOCALAPPDATA)/Fluxion/Engines/{{EngineVersion}}/Editor/</FluxionEditor>
  </PropertyGroup>
  <Import Project="Sdk.props" Sdk="Microsoft.NET.Sdk" />
  <PropertyGroup>
    <RootNamespace>{{Namespace}}.Editor</RootNamespace>
  </PropertyGroup>
  <Import Project="$(FluxionEditor)EditorPlugin.targets" Condition="Exists('$(FluxionEditor)EditorPlugin.targets')" />
  <Import Project="Sdk.targets" Sdk="Microsoft.NET.Sdk" />
  <Target Name="FindFluxionEditor" BeforeTargets="Restore;CoreCompile" Condition="!Exists('$(FluxionEditor)EditorPlugin.targets')">
    <Error Text="There is no Fluxion editor in $(FluxionEditor): open the project in the editor, which builds this, or set the variable FluxionEditor to its folder, with a slash at the end." />
  </Target>
</Project>
