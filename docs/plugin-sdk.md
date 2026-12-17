# Plug-in SDK (`EByte.Splicer.Sdk`)

`EByte.Splicer.Sdk` is an [MSBuild project SDK](https://learn.microsoft.com/visualstudio/msbuild/how-to-use-project-sdk)
for Splicer plug-ins and contract assemblies. It wraps `Microsoft.NET.Sdk`, so everything you know
from a normal class library still applies.

```xml
<Project Sdk="EByte.Splicer.Sdk/0.8.0">
  <PropertyGroup>
    <TargetFramework>net11.0</TargetFramework>
  </PropertyGroup>
</Project>
```

Every plug-in identifies itself with `[assembly: SplicerPlugin("<GUID>", "<Key>")]` in its code; see
[Plug-in identity](concepts.md#plug-in-identity) for what the id and the key mean.

The project file's `<Version>`, `<Description>` and `<Authors>` become the plug-in's version,
description and authors (`PluginDescriptor.Version`, `.Description` and `.Authors`), unless the
attribute sets them; see [Plug-in identity](concepts.md#plug-in-identity):

```xml
<PropertyGroup>
  <Version>1.2.0</Version>
  <Description>Stores files in PostgreSQL.</Description>
  <Authors>Jane Doe, John Doe</Authors>
</PropertyGroup>
```

To set the version once for a whole solution, leave it out of the project files and put it in
`global.json`:

```json
{ "msbuild-sdks": { "EByte.Splicer.Sdk": "0.8.0" } }
```

## What it does

| | |
|---|---|
| Dynamic loading | Sets `EnableDynamicLoading`, so every private dependency is copied into the plug-in folder and listed in its `.deps.json`. |
| Abstractions | References `EByte.Splicer.Abstractions` of the same version as the SDK, for compiling only. The host provides the assembly at run time. |
| Shared packages | Never copies the files of `EByte.Splicer.Abstractions` and `Microsoft.Extensions.DependencyInjection.Abstractions` into the plug-in folder; Splicer always loads them from the host. |
| Contracts | `<SplicerProjectKind>Contract</SplicerProjectKind>` adds `[assembly: SplicerContract]` and builds a plain library. |
| Deployment | `<SplicerDeployDirectory>` copies the build output to `<dir>/<AssemblyName>/` after every build. A project with several target frameworks deploys each one to `<dir>/<framework>/<AssemblyName>/`. Files are copied over what is there; files that are no longer part of the build are not deleted from the target folder, and a `publish/` folder below the output is skipped. |
| Web files | Copies the project's `wwwroot` folder into the build output and so into the plug-in folder, including files that an earlier build step (such as `SplicerNpmBuild`) created. The ASP.NET Core host serves them with `MapPluginStaticFiles`. |
| Frontend build | Optional, off by default: `<SplicerNpmBuild>true</SplicerNpmBuild>` runs `npm run build` before each build (and `npm install` first if `node_modules` is missing); a multi-targeted project runs it once, before its per-framework builds. Let the npm build write its output to `wwwroot`. Files in `node_modules` are never compiled or listed as project items. |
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
DI and others) are part of the shared framework, so a plug-in needs no reference to them.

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
| `SplicerReferenceAbstractions` | `true` | Set to `false` to reference EByte.Splicer.Abstractions yourself. |
| `SplicerVersion` | SDK version | Version of `EByte.Splicer.Abstractions` to reference. |
| `SplicerDeployDirectory` | empty | Host plug-in directory to copy the plug-in into after each build. |
| `SplicerDeployFolderName` | assembly name | Folder name below `SplicerDeployDirectory`. Splicer expects the main assembly to be named like its folder. |
| `SplicerCopyWwwroot` | `true` | Copy `wwwroot/**` into the plug-in folder. |
| `SplicerNpmBuild` | `false` | Run `npm run build` before each build. |
| `SplicerNpmDirectory` | project folder | Folder with the `package.json` for `SplicerNpmBuild`. |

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
    <PackageReference Include="EByte.Splicer.Abstractions" Version="0.8.0" ExcludeAssets="runtime" PrivateAssets="all" />
    <ProjectReference Include="../MyApp.Contracts/MyApp.Contracts.csproj" Private="false" ExcludeAssets="runtime" />
  </ItemGroup>
  <!-- A target, not Content items: MSBuild copies Content items into every project that references
       this one, so the web files would end up in the host's output (and wwwroot) too -->
  <Target Name="CopyWwwroot" AfterTargets="CopyFilesToOutputDirectory">
    <ItemGroup>
      <WebFile Include="wwwroot/**" />
    </ItemGroup>
    <Copy SourceFiles="@(WebFile)" DestinationFiles="@(WebFile->'$(OutDir)wwwroot/%(RecursiveDir)%(Filename)%(Extension)')" SkipUnchangedFiles="true" />
  </Target>
</Project>
```
