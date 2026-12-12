# Changelog

## 0.2.0 (not released yet)

### New

- `EByte.Splicer.AspNetCore`: plug-ins add MVC controllers to a running ASP.NET Core application
  (`AddPluginControllers`, `MapPluginControllers`). See [docs/aspnetcore.md](docs/aspnetcore.md).
- `PluginException.Loaded` and `PluginException.Unloaded`: when a plug-in fails to start during
  `LoadAll` or `Reload`, the plug-ins that did load and the old generation's `UnloadResult`.

### Breaking changes

- The packages target only `net11.0`; `net10.0` is no longer supported.
- `UnloadResult.StopErrors` is an `IReadOnlyList<PluginError>` instead of a list of exceptions. A
  `PluginError` holds the exception's type, message and full text as strings: the exception object
  of a plug-in would keep the plug-in in memory.
- `PluginException` no longer has an inner exception when plug-in code failed, for the same reason;
  the message contains the full exception text.
- A failed start no longer stops `LoadAll` or `Reload`: only the failed plug-in and the plug-ins that
  depend on it stay unloaded, the others are loaded. The `PluginException` is thrown at the end.

## 0.1.0

First release.
