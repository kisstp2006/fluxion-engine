<Project>
  <PropertyGroup>
    <FluxionProjectRoot>$(MSBuildThisFileDirectory)</FluxionProjectRoot>
    <FluxionEngine Condition="'$(FluxionEngine)' == ''">{{Engine}}</FluxionEngine>
    <FluxionEngine Condition="!Exists('$(FluxionEngine)/Fluxion.props') and '$(FLUXION_ENGINE)' != ''">$(FLUXION_ENGINE)</FluxionEngine>
    <FluxionEngine>$([MSBuild]::EnsureTrailingSlash($(FluxionEngine)))</FluxionEngine>
  </PropertyGroup>
  <Import Project="$(FluxionEngine)Fluxion.props" />
</Project>
