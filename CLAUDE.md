# Splicer: rules for contributors (humans and AI agents)

Splicer is a plug-in framework for modern .NET whose main feature is unloading plug-ins completely
at run time (collectible `AssemblyLoadContext`). Pure in-process .NET, no RPC.

## Language

Everything in this repository is written in English: code, comments, XML docs, README and docs,
exception messages, test names, commit messages and pull requests.

## Code rules

- **One type per file.** Classes, records, structs, interfaces, enums, delegates and attributes
  each get their own file, named after the type. This includes nested helper types: move them out.
- **Namespaces start with `EByte` and mirror the folders.** The project folder is the root
  namespace (`src/EByte.Splicer`), each subfolder adds a segment (`src/EByte.Splicer/Loading` is
  `EByte.Splicer.Loading`); samples are `EByte.Splicer.Samples.<folder>`. The build enforces this
  (IDE0130). Group a project's files into subfolders by topic instead of keeping them flat; public
  API types that hosts and plug-in authors use every day stay in the root namespace.
- **Variable names follow the type name**: `HttpClient httpClient`, `PluginDescriptor pluginDescriptor`,
  not `client`, `descriptor` or `d`. A role may come first to tell two apart (`hostServiceProvider`,
  `providedVersion`). Conventions that stay: `ex` for exceptions, `e` for event args,
  `IServiceCollection services`, `IEndpointRouteBuilder endpoints`, short lambda parameters, and
  collections, delegates and primitives named after their role (`List<GraphNode> nodes`).
- **Private fields are `_camelCase`**, static ones too: `_caches`, not `s_caches` (no `s_` or
  `t_` prefixes). Constants stay PascalCase.
- **Methods have block bodies**: no expression-bodied (`=>`) methods, constructors, operators or
  local functions; write `{ return ...; }`. LINQ with lambdas inside a method is fine. Expression-bodied
  properties stay allowed. The build enforces this (IDE0021-IDE0024, IDE0061).
- **No Minimal APIs**: HTTP endpoints are controller actions (`[ApiController]`), not
  `MapGet`/`MapPost` handlers, in samples and tests as well as in the libraries.
- **Controllers get their services through constructor injection**, not `[FromServices]` on action
  parameters.
- **No lambdas for "normal" methods**: logic lives in named methods. Lambdas are for short inline
  expressions only (LINQ, a one-line callback, a DI factory); never as an endpoint handler, an event
  handler with several statements, or a `Func`/`Action` variable that stands in for a method.
- **No top-level statements**: `Program` is a class with a `Main` method. The build enforces this
  (IDE0211).
- **No "DTO"**: never use the term DTO (or a `Dto` suffix) in names, comments or docs. Name API shapes
  by their HTTP role: `...Response` for what an endpoint returns, `...Request` for a body the client
  sends, no suffix when the name is clear without one.
- **XML documentation** on at least every public and protected member: types, constructors,
  properties, methods, events, interface members. The build enforces this (CS1591 is an error).
- **Deliberate access modifiers.** Default to `internal` (or `private`); make something `public`
  only if it is part of the API that hosts or plug-in authors use. Seal classes not designed for
  inheritance.
- **Aim for files under about 300 lines.** This is a guideline, not a hard limit: split a file when
  it holds more than one responsibility, not just to get below the number. Never move code into
  helpers where it does not belong only to save lines.
- Follow the official
  [.NET C# coding conventions](https://learn.microsoft.com/en-us/dotnet/csharp/fundamentals/coding-style/coding-conventions)
  (enforced in part by `.editorconfig`).

## Commits

Commit messages and pull request titles follow
[Conventional Commits](https://www.conventionalcommits.org/en/v1.0.0/): `<type>(<optional scope>): <summary>`,
such as `feat(aspnetcore): serve plug-in static files` or `fix(watcher): reload after a rename`. Types:
`feat`, `fix`, `refactor`, `perf`, `test`, `docs`, `build`, `ci`, `chore`; a breaking change gets `!`
after the type or scope.

## Unload safety

Code in `src/EByte.Splicer` must never keep a strong reference to plug-in objects, types or load
contexts after a plug-in is unloaded. Methods that touch plug-in types are marked
`[MethodImpl(MethodImplOptions.NoInlining)]`. Every feature that hands plug-in objects around
needs a test that unloads and calls `UnloadResult.WaitForCollection`.

## Build and test

```sh
dotnet test                              # .NET 11 SDK
eng/pack.sh --suffix dev                 # NuGet packages (net11.0)
tests/PackageSmoke/run.sh "$(cat artifacts/packages/version.txt)"   # end-to-end test of the packages
```

The samples use the plug-in SDK's build logic straight from `src/EByte.Splicer.Sdk/Sdk`, so a change
there is covered by `dotnet test`. Releases: [docs/releasing.md](docs/releasing.md). Never push a
release tag or publish packages without the maintainer's explicit go-ahead.
