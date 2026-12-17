# EByte.Splicer.Sdk

An MSBuild project SDK for [Splicer](https://github.com/eleasar-b/splicer) plug-ins. It wraps
`Microsoft.NET.Sdk` and takes care of the plug-in boilerplate:

- enables dynamic loading (`EnableDynamicLoading`), so all private dependencies land in the
  plug-in folder,
- references `EByte.Splicer.Abstractions` at compile time only (the host provides it),
- keeps assemblies the host provides out of the plug-in folder,
- `SplicerShared="true"` on a reference: compile against it, but do not copy it (host contracts
  and other plug-ins' contracts),
- `<SplicerProjectKind>Contract</SplicerProjectKind>`: adds `[assembly: SplicerContract]`,
- `<SplicerDeployDirectory>`: copies the plug-in into `<dir>/<AssemblyName>/` after every build,
- copies `wwwroot/**` into the plug-in folder; `<SplicerNpmBuild>true</SplicerNpmBuild>` runs
  `npm run build` before each build.

```xml
<Project Sdk="EByte.Splicer.Sdk/0.8.0">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <SplicerDeployDirectory>../MyApp/bin/plugins</SplicerDeployDirectory>
  </PropertyGroup>
  <ItemGroup>
    <ProjectReference Include="../MyApp.Contracts/MyApp.Contracts.csproj" SplicerShared="true" />
    <ProjectReference Include="../Greeter.Contracts/Greeter.Contracts.csproj" SplicerShared="true" />
  </ItemGroup>
</Project>
```
