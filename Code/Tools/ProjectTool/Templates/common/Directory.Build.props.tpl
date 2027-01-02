<Project InitialTargets="FluxionFindSource">
  <PropertyGroup>
    <!-- The engine that the game is made with. -->
    <FluxionVersion>{{EngineVersion}}</FluxionVersion>
    <FluxionProjectRoot>$(MSBuildThisFileDirectory)</FluxionProjectRoot>
    <TargetFramework>net10.0</TargetFramework>
    <Nullable>enable</Nullable>
    <ImplicitUsings>enable</ImplicitUsings>
  </PropertyGroup>
  <!-- Says where the engine's source is on this computer, if the game is built with that: "fluxion use source <folder>" writes it. -->
  <Import Project="$(MSBuildThisFileDirectory)Fluxion.local.props" Condition="Exists('$(MSBuildThisFileDirectory)Fluxion.local.props')" />
  <Import Project="$(FluxionSource)/Fluxion.props" Condition="Exists('$(FluxionSource)/Fluxion.props')" />
  <!-- The packages of an installed engine need no network. A game that takes packages of others too has NuGet ask for known faults in them where NuGetAudit is true. -->
  <PropertyGroup Condition="'$(FluxionSource)' == ''">
    <FluxionEngines Condition="'$(FluxionEngines)' == ''">$(LOCALAPPDATA)/Fluxion/Engines</FluxionEngines>
    <FluxionPackages>$(FluxionEngines)/$(FluxionVersion)/Packages</FluxionPackages>
    <NuGetAudit Condition="'$(NuGetAudit)' == ''">false</NuGetAudit>
    <RestoreAdditionalProjectFallbackFolders Condition="Exists('$(FluxionPackages)')">$(RestoreAdditionalProjectFallbackFolders);$(FluxionPackages)</RestoreAdditionalProjectFallbackFolders>
  </PropertyGroup>
  <Target Name="FluxionFindSource" Condition="'$(FluxionSource)' != '' and !Exists('$(FluxionSource)/Fluxion.props')">
    <Error File="$(MSBuildThisFileDirectory)Fluxion.local.props" Text="The engine's source is not in $(FluxionSource): write its folder into this file, or delete the file to build with the installed engine." />
  </Target>
</Project>
