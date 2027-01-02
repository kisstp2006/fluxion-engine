<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <OutputType>{{OutputType}}</OutputType>
    <RootNamespace>{{Namespace}}</RootNamespace>
    <AssemblyName>{{Namespace}}</AssemblyName>
    <ApplicationIcon>icon.ico</ApplicationIcon>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../Plugins/Plugins.csproj" />
    <None Include="../scenes/**/*" LinkBase="scenes" />
    <None Include="../Assets/**/*" LinkBase="Assets" />
    <!-- GameActions, GameAssets, GameAnimators and GameGraphs are generated from these files. -->
    <AdditionalFiles Include="$(FluxionProjectRoot)project.fluxion;$(FluxionProjectRoot)**/*.uid;$(FluxionProjectRoot)**/*.animator;$(FluxionProjectRoot)**/*.fxgraph"
                     Exclude="$(FluxionProjectRoot)**/bin/**;$(FluxionProjectRoot)**/obj/**;$(FluxionProjectRoot).fluxion/**" />
  </ItemGroup>
</Project>
