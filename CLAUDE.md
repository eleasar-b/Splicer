# Splicer: rules for contributors (humans and AI agents)

Splicer is a plug-in framework for modern .NET whose main feature is unloading plug-ins completely
at run time (collectible `AssemblyLoadContext`). Pure in-process .NET, no RPC.

## Language

Everything in this repository is written in English: code, comments, XML docs, README and docs,
exception messages, test names, commit messages and pull requests.

## Code rules

- **One type per file.** Classes, records, structs, interfaces, enums, delegates and attributes
  each get their own file, named after the type. This includes nested helper types: move them out.
- **XML documentation** on at least every public and protected member: types, constructors,
  properties, methods, events, interface members. The build enforces this (CS1591 is an error).
- **Deliberate access modifiers.** Default to `internal` (or `private`); make something `public`
  only if it is part of the API that hosts or plug-in authors use. Seal classes not designed for
  inheritance.
- **No file longer than 300 lines.** Split it instead. A justified exception needs the maintainer's
  approval *before* the file grows past the limit.
- Follow the official
  [.NET C# coding conventions](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/coding-conventions)
  (enforced in part by `.editorconfig`).

## Unload safety

Code in `src/Splicer` must never keep a strong reference to plug-in objects, types or load
contexts after a plug-in is unloaded. Methods that touch plug-in types are marked
`[MethodImpl(MethodImplOptions.NoInlining)]`. Every feature that hands plug-in objects around
needs a test that unloads and calls `UnloadResult.WaitForCollection`.

## Build and test

```sh
dotnet test                              # .NET 10 SDK
dotnet test -p:SplicerTfm=net11.0        # .NET 11 SDK
eng/pack.sh --suffix dev                 # NuGet packages (net10.0 + net11.0, needs the .NET 11 SDK)
tests/PackageSmoke/run.sh "$(cat artifacts/packages/version.txt)"   # end-to-end test of the packages
```

The samples use the plug-in SDK's build logic straight from `src/Splicer.Sdk/Sdk`, so a change
there is covered by `dotnet test`. Releases: [docs/releasing.md](docs/releasing.md). Never push a
release tag or publish packages without the maintainer's explicit go-ahead.
