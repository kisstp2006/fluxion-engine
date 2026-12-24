<Project InitialTargets="FluxionFindEngine">
  <PropertyGroup>
    <FluxionProjectRoot>$(MSBuildThisFileDirectory)</FluxionProjectRoot>
    <FluxionEngine Condition="'$(FluxionEngine)' == ''">{{Engine}}</FluxionEngine>
    <FluxionEngine Condition="!Exists('$(FluxionEngine)/Fluxion.props') and '$(FLUXION_ENGINE)' != ''">$(FLUXION_ENGINE)</FluxionEngine>
    <FluxionEngine>$([MSBuild]::EnsureTrailingSlash($(FluxionEngine)))</FluxionEngine>
  </PropertyGroup>
  <Import Project="$(FluxionEngine)Fluxion.props" Condition="Exists('$(FluxionEngine)Fluxion.props')" />
  <Target Name="FluxionFindEngine" Condition="!Exists('$(FluxionEngine)Fluxion.props')">
    <Error File="$(MSBuildThisFileFullPath)" Text="The engine is not in $(FluxionEngine): set the environment variable FLUXION_ENGINE to its folder, or write the folder into this file." />
  </Target>
</Project>
