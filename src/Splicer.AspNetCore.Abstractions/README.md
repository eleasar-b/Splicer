# EByte.Splicer.AspNetCore.Abstractions

The `[assembly: SplicerWebPlugin]` attribute, with which a [Splicer](https://github.com/eleasar-b/splicer)
plug-in describes its web frontend for `EByte.Splicer.AspNetCore`:

```csharp
[assembly: SplicerPlugin("a498f8b3-21fa-40b1-9a72-0ad519269204", "TodoApi")]
[assembly: SplicerWebPlugin(FrontendEntry = "index.js", Icon = "icon.svg")]
```

Both paths are relative to the plug-in's `wwwroot` folder. The host reads the attribute from the
plug-in's metadata and offers it as `PluginDescriptor.FrontendEntry` and `PluginDescriptor.Icon`.
The core packages (`EByte.Splicer.Abstractions`, `EByte.Splicer`) know nothing about the web.

Reference the package like any other package. Nothing in it runs: the small assembly may be copied
into the plug-in folder, where it is loaded and unloaded with the plug-in if anything reads the
attribute through reflection.
