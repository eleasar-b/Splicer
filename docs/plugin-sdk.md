# Plug-in SDK (`EByte.Splicer.Sdk`)

`EByte.Splicer.Sdk` is an [MSBuild project SDK](https://learn.microsoft.com/visualstudio/msbuild/how-to-use-project-sdk)
for Splicer plug-ins and contract assemblies. It wraps `Microsoft.NET.Sdk`, so everything you know
from a normal class library still applies.

```xml
<Project Sdk="EByte.Splicer.Sdk/0.2.0">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
  </PropertyGroup>
</Project>
```

To set the version once for a whole solution, leave it out of the project files and put it in
`global.json`:

```json
{ "msbuild-sdks": { "EByte.Splicer.Sdk": "0.2.0" } }
```

## What it does

| | |
|---|---|
| Dynamic loading | Sets `EnableDynamicLoading`, so every private dependency is copied into the plug-in folder and listed in its `.deps.json`. |
| Abstractions | References `EByte.Splicer.Abstractions` of the same version as the SDK, for compiling only. The host provides the assembly at run time. |
| Shared packages | Never copies the files of `EByte.Splicer.Abstractions` and `Microsoft.Extensions.DependencyInjection.Abstractions` into the plug-in folder; Splicer always loads them from the host. |
| Contracts | `<SplicerProjectKind>Contract</SplicerProjectKind>` adds `[assembly: SplicerContract]` and builds a plain library. |
| Deployment | `<SplicerDeployDirectory>` copies the build output to `<dir>/<AssemblyName>/` after every build. A project with several target frameworks deploys each one to `<dir>/<framework>/<AssemblyName>/`. Files are copied over what is there; files that are no longer part of the build are not deleted from the target folder, and a `publish/` folder below the output is skipped. |
| Central package management | With `ManagePackageVersionsCentrally`, the Abstractions reference uses `VersionOverride`, so no `PackageVersion` entry is needed. |

## Shared references

A plug-in usually references three kinds of assemblies:

1. **Its own dependencies and its own contract assemblies.** Plain references; they are copied
   into the plug-in folder.
2. **Contracts of the host** (for example `MyApp.Contracts` with the host services and `ICommand`).
   The host loads them, and every plug-in must use the host's copy.
3. **Contracts of other plug-ins** (for example `Greeter.Contracts`). The plug-in that ships them
   exports them, and Splicer hands every consumer that exact assembly.

Mark 2 and 3 with `SplicerShared="true"`. The reference is used for compiling, but its files are
not copied:

```xml
<ItemGroup>
  <ProjectReference Include="../MyApp.Contracts/MyApp.Contracts.csproj" SplicerShared="true" />
  <ProjectReference Include="../Greeter.Contracts/Greeter.Contracts.csproj" SplicerShared="true" />
  <PackageReference Include="MyApp.Contracts" Version="1.0.0" SplicerShared="true" />
</ItemGroup>
```

Since .NET 11, the `Microsoft.Extensions.*.Abstractions` packages (logging, options, configuration,
DI and others) are part of the shared framework. A `net11.0` plug-in needs no reference to them;
on `net10.0`, reference them with `SplicerShared="true"`.

On a `ProjectReference` this sets `Private="false"` and `ExcludeAssets="runtime"`, so neither the
project's own assembly nor its package dependencies are copied. The shared project's own project
references are not covered: .NET adds them to the plug-in as ordinary transitive project references,
and their assemblies would be copied. List each of them with `SplicerShared="true"` as well:

```xml
<!-- MyApp.Contracts references MyApp.Core -->
<ProjectReference Include="../MyApp.Contracts/MyApp.Contracts.csproj" SplicerShared="true" />
<ProjectReference Include="../MyApp.Core/MyApp.Core.csproj" SplicerShared="true" />
```

On a `PackageReference` it removes the package's run-time files from the output. To share a package that you do not reference directly,
add `<SplicerSharedPackage Include="Package.Id" />`.

The host must actually provide what a plug-in shares: list host contract assemblies in
`options.SharedAssemblies` or expose host services with `options.ExposeHostService<T>()`.

Set `SplicerShared`, `SplicerProjectKind` and the other properties below in the project file or in
`Directory.Build.props`. The SDK reads them right after the project file, so values set in
`Directory.Build.targets` come too late.

## Properties

| Property | Default | Meaning |
|---|---|---|
| `SplicerProjectKind` | `Plugin` | `Plugin` or `Contract`. |
| `SplicerReferenceAbstractions` | `true` | Set to `false` to reference Splicer.Abstractions yourself. |
| `SplicerVersion` | SDK version | Version of `EByte.Splicer.Abstractions` to reference. |
| `SplicerDeployDirectory` | empty | Host plug-in directory to copy the plug-in into after each build. |
| `SplicerDeployFolderName` | assembly name | Folder name below `SplicerDeployDirectory`. Splicer expects the main assembly to be named like its folder. |

## Without the SDK

The SDK only saves typing. Nearly the same plug-in with `Microsoft.NET.Sdk` (the SDK also keeps
`Microsoft.Extensions.DependencyInjection.Abstractions` out of the folder when it is referenced
directly, and checks the project kind):

```xml
<Project Sdk="Microsoft.NET.Sdk">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
    <EnableDynamicLoading>true</EnableDynamicLoading>
  </PropertyGroup>
  <ItemGroup>
    <PackageReference Include="EByte.Splicer.Abstractions" Version="0.2.0" ExcludeAssets="runtime" PrivateAssets="all" />
    <ProjectReference Include="../MyApp.Contracts/MyApp.Contracts.csproj" Private="false" ExcludeAssets="runtime" />
  </ItemGroup>
</Project>
```
