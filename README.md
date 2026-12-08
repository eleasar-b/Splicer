# Splicer

Plug-in-Framework für modernes .NET: Plug-ins werden zur Laufzeit in eigene, entladbare
`AssemblyLoadContext`s geladen und können **vollständig entladen** werden, samt Assemblies.
Plug-ins können sich gegenseitig direkt über Interfaces nutzen, ohne RPC.

> Status: Prototyp (Schritt 1). Gebaut mit dem .NET-10-SDK; Ziel ist .NET 11
> (`dotnet build -p:SplicerTfm=net11.0`).

## Konzept

- Jedes Plug-in liegt in einem eigenen Ordner mit `plugin.json`:
  ```jsonc
  { "id": "Shouter", "assembly": "Shouter.dll", "dependsOn": ["Greeter"], "exports": [] }
  ```
- **Geteilte Assemblies** (`Splicer.Abstractions` und was der Host angibt) kommen aus dem
  Default-Kontext.
- **Exports:** Ein Plug-in gibt Contract-Assemblies frei (z. B. `Greeter.Contracts`). Abhängige
  Plug-ins bekommen genau diese Instanz, dadurch sind die Interface-Typen identisch und Aufrufe
  sind normale .NET-Aufrufe.
- **Services:** `context.Provide<IGreeter>(...)` / `context.Require<IGreeter>()`. Ein Plug-in darf
  nur Services von Plug-ins nutzen, die es in `dependsOn` angibt.
- **Kaskadierendes Entladen:** `host.Unload("Greeter")` stoppt und entlädt zuerst alle abhängigen
  Plug-ins. `result.WaitForCollection()` prüft, ob die Assemblies wirklich aus dem Speicher sind,
  `result.StillAlive` nennt die, die noch festgehalten werden.
- DLLs werden per Stream geladen und daher nicht gesperrt.

## Sicherheit

`AssemblyLoadContext` isoliert Abhängigkeiten, ist aber **keine Sicherheits-Sandbox**. Plug-ins
laufen mit vollen Rechten im Host-Prozess. Lade nur Plug-ins, denen du vertraust.

## Aufbau

| Pfad | Inhalt |
|---|---|
| `src/Splicer.Abstractions` | `IPlugin`, `IPluginContext` (vom Host geteilt) |
| `src/Splicer` | `PluginHost`, Ladekontext, Manifest |
| `samples/` | `Greeter` (bietet `IGreeter`), `Shouter` (nutzt `IGreeter`), `Leaky` (absichtliches Leck) |
| `tests/Splicer.Tests` | Tests zu Laden, Plug-in-Referenzen und Entladen |

```sh
dotnet test
```
